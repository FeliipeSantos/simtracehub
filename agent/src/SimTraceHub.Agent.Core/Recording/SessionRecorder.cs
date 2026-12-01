using SimTraceHub.Agent.Core.Model;
using SimTraceHub.Agent.Core.Sources;

namespace SimTraceHub.Agent.Core.Recording;

public sealed class RecorderOptions
{
    /// <summary>A batch is closed at least this often while driving.</summary>
    public TimeSpan MaxBatchAge { get; init; } = TimeSpan.FromSeconds(10);
    public int MaxSamplesPerBatch { get; init; } = 3000;
    /// <summary>Not driving for longer than this (menus, garage) ends the session.</summary>
    public TimeSpan IdleSessionTimeout { get; init; } = TimeSpan.FromSeconds(90);
    /// <summary>
    /// Games that do not report the track (see <see cref="TelemetryFrame.DeferredTrack"/>) also reload the event at every
    /// restart: driving again the same car on the same track within this time continues the session.
    /// </summary>
    public TimeSpan ResumeWindow { get; init; } = TimeSpan.FromMinutes(30);
    /// <summary>How long to wait after crossing the line for the game to publish the lap time.</summary>
    /// <summary>How often the channels that change slowly (temperatures, pressures, wear, fuel) are sent.</summary>
    public TimeSpan SlowChannelInterval { get; init; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan LapTimeSettle { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>Validity-flag changes this close to the line are attributed to the next lap.</summary>
    public TimeSpan ValidityCrossingWindow { get; init; } = TimeSpan.FromMilliseconds(500);
}

/// <summary>
/// Turns a stream of frames into telemetry batches (schema v1). Detects sessions and laps, closes each lap with the
/// time reported by the game (never computed from samples), and splits samples into batches by lap, size and age.
/// Not thread-safe: called from the capture thread only.
/// </summary>
public sealed class SessionRecorder(RecorderOptions options, Func<DateTimeOffset> clock, string deviceTag)
{
    private sealed class PendingLap
    {
        public int Number;
        public DateTimeOffset CrossedAt;
        public int? BaselineLastLapMs;
        public bool InvalidSeen;
        /// <summary>Driven time at the line.</summary>
        public double DrivenAt;
        public int[]? Sectors;
        public DateTimeOffset? StartedAt;
        public string? TrackCondition;
        public string? TyreCompound;
        public float? AirTempC;
        public float? TrackTempC;
    }

    private sealed class ActiveSession
    {
        public required string Key;
        public required BatchSession Info;
        public int CurrentLap;
        /// <summary>The current lap number was already closed (finished without the game advancing the lap number).</summary>
        public bool CurrentLapClosed;
        // Game's "current lap invalid" flag. Games keep it set once a lap is invalidated and clear it on the next
        // lap, so the lap verdict is the flag state at the END of the lap (not "ever seen"), which ignores leftovers
        // from the garage, pit lane or out lap that belong to the same lap counter.
        public bool? InvalidFlag;
        public bool? InvalidFlagPrevious;
        public DateTimeOffset InvalidFlagChangedAt;
        public int[]? CurrentLapSectors;
        public DateTimeOffset? CurrentLapStartedAt;
        // Conditions last seen during the current lap (the state at the end of the lap is the one kept).
        public string? CurrentLapCondition;
        public string? CurrentLapCompound;
        public float? CurrentLapAirTemp;
        public float? CurrentLapTrackTemp;
        public int? LastSeenLastLapMs;
        public readonly LapKinds Kinds = new();
        public DateTimeOffset? NotDrivingSince;
        public DateTimeOffset LastSampleAt = DateTimeOffset.MinValue;
        public DateTimeOffset BatchOpenedAt;
        public DateTimeOffset SlowAt = DateTimeOffset.MinValue;
        public int SlowLap = int.MinValue;
        /// <summary>Batches waiting for the track to be recognised (see <see cref="TelemetryFrame.DeferredTrack"/>).</summary>
        public readonly List<TelemetryBatch> Held = [];
        public readonly List<BatchSample> Samples = [];
        public readonly List<BatchLap> ClosedLaps = [];
        public PendingLap? Pending;
        public required TelemetryFrame First;
        /// <summary>Added to the lap numbers of the game when this continues an earlier session.</summary>
        public int LapOffset;
        public int FirstLap;
    }

    private sealed record Ended(BatchSession Info, string? SessionKey, int Lap, int LapOffset, DateTimeOffset At);

    private Ended? _previous;

    private ActiveSession? _session;

    public bool HasActiveSession => _session is not null;
    public string? ActiveClientSessionId => _session?.Info.ClientSessionId;
    public int CurrentLap => _session?.CurrentLap ?? 0;

    /// <summary>Feeds a frame (or null when the game disconnected) and returns the batches ready to send.</summary>
    public IReadOnlyList<TelemetryBatch> Push(TelemetryFrame? frame)
    {
        var now = clock();
        var output = new List<TelemetryBatch>();

        if (frame is null)
        {
            EndSession(output, now);
            return output;
        }

        var key = $"{frame.Simulator}|{(frame.DeferredTrack ? string.Empty : frame.Track)}|{frame.Car}|{(frame.DeferredTrack ? null : frame.SessionType)}|{frame.SessionKey}";
        if (_session is not null && (_session.Key != key || (frame.IsDriving && frame.Lap < _session.CurrentLap && frame.Lap <= 1)))
            EndSession(output, now); // new session, or the session was restarted

        if (_session is { Info.Track: "" } waiting && frame.Track.Length > 0)
        {
            // Recognised: everything held so far belongs to this track.
            waiting.Info.Track = frame.Track;
            waiting.Info.SessionType = frame.SessionType;
            Resume(waiting, now);
            output.AddRange(waiting.Held);
            waiting.Held.Clear();
        }

        if (!frame.IsDriving)
        {
            if (_session is not null)
            {
                _session.NotDrivingSince ??= now;
                ResolvePendingLap(_session, frame, now);
                var idle = frame.DeferredTrack ? options.ResumeWindow : options.IdleSessionTimeout;
                if (now - _session.NotDrivingSince > idle) EndSession(output, now);
                else if (_session.ClosedLaps.Count > 0 || BatchIsOld(_session, now)) Emit(_session, output, completed: false, now);
            }
            return output;
        }

        if (_session is null)
        {
            _session = Start(frame, key, now);
            if (frame.Track.Length > 0) Resume(_session, now);
        }
        var s = _session;
        s.NotDrivingSince = null;
        s.Kinds.Push(now, frame.InPit, frame.Caution);

        TrackLap(s, frame, now);
        ResolvePendingLap(s, frame, now);
        AddSample(s, frame, now);

        if (s.ClosedLaps.Count > 0 || s.Samples.Count >= options.MaxSamplesPerBatch || BatchIsOld(s, now))
            Emit(s, output, completed: false, now);

        return output;
    }

    /// <summary>Closes the session (e.g. the agent is shutting down) and returns the final batch.</summary>
    public IReadOnlyList<TelemetryBatch> Finish()
    {
        var output = new List<TelemetryBatch>();
        EndSession(output, clock());
        return output;
    }

    private ActiveSession Start(TelemetryFrame frame, string key, DateTimeOffset now) => new()
    {
        Key = key,
        Info = new BatchSession
        {
            ClientSessionId = $"{frame.Simulator}-{deviceTag}-{now:yyyyMMdd'T'HHmmss}-{Guid.NewGuid().ToString("N")[..6]}",
            Simulator = frame.Simulator,
            Track = frame.Track,
            Car = frame.Car,
            SessionType = frame.SessionType,
            StartedAt = now,
        },
        First = frame,
        FirstLap = frame.Lap,
        CurrentLap = frame.Lap,
        CurrentLapStartedAt = now,
        LastSeenLastLapMs = frame.LastLapTimeMs,
        BatchOpenedAt = now,
    };

    private void TrackLap(ActiveSession s, TelemetryFrame frame, DateTimeOffset now)
    {
        if (frame.Lap > s.CurrentLap)
        {
            // Crossed the line: the finished lap waits for the game to publish its time.
            if (s.CurrentLap > 0 && !s.CurrentLapClosed)
            {
                if (s.Pending is not null) ClosePending(s, s.Pending, s.LastSeenLastLapMs);
                s.Pending = new PendingLap
                {
                    Number = s.CurrentLap,
                    CrossedAt = now,
                    BaselineLastLapMs = s.LastSeenLastLapMs,
                    InvalidSeen = LapEndedInvalid(s, now),
                    DrivenAt = s.Kinds.Driven,
                    Sectors = s.CurrentLapSectors,
                    StartedAt = s.CurrentLapStartedAt,
                    TrackCondition = s.CurrentLapCondition,
                    TyreCompound = s.CurrentLapCompound,
                    AirTempC = s.CurrentLapAirTemp,
                    TrackTempC = s.CurrentLapTrackTemp,
                };
            }
            s.CurrentLap = frame.Lap;
            s.CurrentLapClosed = false;
            s.InvalidFlag = null;
            s.InvalidFlagPrevious = null;
            s.CurrentLapSectors = null;
            s.CurrentLapStartedAt = now;
            s.CurrentLapCondition = null;
            s.CurrentLapCompound = null;
            s.CurrentLapAirTemp = null;
            s.CurrentLapTrackTemp = null;
        }

        if (frame.Lap == s.CurrentLap)
        {
            if (frame.TrackCondition is not null) s.CurrentLapCondition = frame.TrackCondition;
            if (!string.IsNullOrWhiteSpace(frame.TyreCompound)) s.CurrentLapCompound = frame.TyreCompound.Trim();
            if (SourceUtil.AmbientTemp(frame.AirTempC) is { } air) s.CurrentLapAirTemp = air;
            if (SourceUtil.AmbientTemp(frame.TrackTempC) is { } track) s.CurrentLapTrackTemp = track;
        }

        if (frame.CurrentLapInvalid is { } invalid && frame.Lap == s.CurrentLap && invalid != s.InvalidFlag)
        {
            s.InvalidFlagPrevious = s.InvalidFlag;
            s.InvalidFlag = invalid;
            s.InvalidFlagChangedAt = now;
        }
        if (frame.CurrentLapSectorsMs is { Length: > 0 } sectors && frame.Lap == s.CurrentLap) s.CurrentLapSectors = sectors;
    }

    private void ResolvePendingLap(ActiveSession s, TelemetryFrame frame, DateTimeOffset now)
    {
        var pending = s.Pending;
        if (pending is not null)
        {
            var published = frame.LastLapTimeMs is not null && frame.LastLapTimeMs != pending.BaselineLastLapMs;
            if (published || now - pending.CrossedAt >= options.LapTimeSettle)
            {
                var lapTime = published ? frame.LastLapTimeMs : null;
                ClosePending(s, pending, lapTime, frame.LastLapValid, frame.LastLapSectorsMs);
            }
        }
        else if (frame.LastLapTimeMs is { } lastLap && lastLap != s.LastSeenLastLapMs && !s.CurrentLapClosed
                 && s.CurrentLap > 0 && frame.Lap == s.CurrentLap)
        {
            // The game published a new lap time without advancing the lap number (e.g. the final lap of a session,
            // or a game that updates the time just before the lap counter): the current lap is finished.
            ClosePending(s, new PendingLap
            {
                Number = s.CurrentLap,
                CrossedAt = now,
                InvalidSeen = LapEndedInvalid(s, now),
                DrivenAt = s.Kinds.Driven,
                Sectors = s.CurrentLapSectors,
                StartedAt = s.CurrentLapStartedAt,
                TrackCondition = s.CurrentLapCondition,
                TyreCompound = s.CurrentLapCompound,
                AirTempC = s.CurrentLapAirTemp,
                TrackTempC = s.CurrentLapTrackTemp,
            }, lastLap, frame.LastLapValid, frame.LastLapSectorsMs);
            s.CurrentLapClosed = true;
        }
        if (frame.LastLapTimeMs is not null) s.LastSeenLastLapMs = frame.LastLapTimeMs;
    }

    private static void ClosePending(ActiveSession s, PendingLap pending, int? lapTimeMs, bool? reportedValid = null,
        int[]? reportedSectors = null)
    {
        s.Pending = null;
        s.ClosedLaps.Add(new BatchLap
        {
            LapNumber = pending.Number,
            LapTimeMs = lapTimeMs,
            IsValid = reportedValid ?? !pending.InvalidSeen,
            StartedAt = pending.StartedAt,
            SectorTimesMs = CompleteSectors(reportedSectors ?? pending.Sectors, lapTimeMs),
            TrackCondition = pending.TrackCondition,
            TyreCompound = pending.TyreCompound,
            AirTempC = pending.AirTempC,
            TrackTempC = pending.TrackTempC,
            Kind = s.Kinds.Of(pending.DrivenAt, lapTimeMs, raceStart: pending.Number == 1 && s.Info.SessionType == "race"),
        });
    }

    /// <summary>
    /// Flag state shortly before the line: changes in the last <see cref="RecorderOptions.ValidityCrossingWindow"/> are
    /// ignored because some games already reset the flag for the next lap at the crossing frame.
    /// </summary>
    private bool LapEndedInvalid(ActiveSession s, DateTimeOffset crossedAt)
    {
        if (s.InvalidFlag is null) return false;
        return crossedAt - s.InvalidFlagChangedAt >= options.ValidityCrossingWindow
            ? s.InvalidFlag.Value
            : s.InvalidFlagPrevious ?? false;
    }

    /// <summary>Adds the final sector (lap time minus the others) when the game only published the earlier ones.</summary>
    internal static int[]? CompleteSectors(int[]? sectors, int? lapTimeMs)
    {
        if (sectors is not { Length: > 0 }) return null;
        if (lapTimeMs is null || sectors.Length != 2) return sectors;
        var last = lapTimeMs.Value - sectors.Sum();
        return last > 0 ? [.. sectors, last] : sectors;
    }

    private void AddSample(ActiveSession s, TelemetryFrame f, DateTimeOffset now)
    {
        // Samples are keyed by (session, time) on the server: timestamps must be strictly increasing.
        var t = now <= s.LastSampleAt ? s.LastSampleAt.AddTicks(10) : now;
        s.LastSampleAt = t;

        var slow = f.Lap != s.SlowLap || now - s.SlowAt >= options.SlowChannelInterval;
        if (slow) (s.SlowAt, s.SlowLap) = (now, f.Lap);
        var extra = f.Extra?.Where(kv => double.IsFinite(kv.Value) && (slow || !Channels.IsSlow(kv.Key))).Take(32).ToDictionary();

        s.Samples.Add(new BatchSample
        {
            T = t,
            Lap = Math.Max(0, f.Lap),
            Distance = f.Distance is >= 0 ? f.Distance : null,
            Speed = f.Speed is >= 0 and <= 1000 ? f.Speed : null,
            Throttle = f.Throttle,
            Brake = f.Brake,
            Rpm = f.Rpm is >= 0 and <= 30000 ? f.Rpm : null,
            Gear = f.Gear,
            Steering = f.Steering,
            PosX = f.PosX,
            PosY = f.PosY,
            PosZ = f.PosZ,
            TyreTemp = f.TyreTempFl is null && f.TyreTempFr is null && f.TyreTempRl is null && f.TyreTempRr is null
                ? null
                : new TyreTemps { Fl = f.TyreTempFl, Fr = f.TyreTempFr, Rl = f.TyreTempRl, Rr = f.TyreTempRr },
            Extra = extra is { Count: > 0 } ? extra : null,
        });
    }

    private bool BatchIsOld(ActiveSession s, DateTimeOffset now) => s.Samples.Count > 0 && now - s.BatchOpenedAt >= options.MaxBatchAge;

    /// <summary>Continues the previous session when it was the same car on the same track a short while ago.</summary>
    private void Resume(ActiveSession s, DateTimeOffset now)
    {
        if (!s.First.DeferredTrack || _previous is not { } prev || s.Info.StartedAt - prev.At > options.ResumeWindow) return;
        if ((prev.Info.Simulator, prev.Info.Track, prev.Info.Car, prev.Info.SessionType)
            != (s.Info.Simulator, s.Info.Track, s.Info.Car, s.Info.SessionType)) return;
        s.Info.ClientSessionId = prev.Info.ClientSessionId;
        s.Info.StartedAt = prev.Info.StartedAt;
        // Same run (e.g. the connection dropped for a moment): the game goes on counting. New run: it starts over.
        s.LapOffset = prev.SessionKey == s.First.SessionKey && s.FirstLap >= prev.Lap ? prev.LapOffset : prev.LapOffset + prev.Lap;
        foreach (var batch in s.Held) Renumber(batch, s.LapOffset);
    }

    private static void Renumber(TelemetryBatch batch, int offset)
    {
        if (offset == 0) return;
        foreach (var l in batch.Laps) l.LapNumber += offset;
        foreach (var x in batch.Samples.Where(x => x.Lap > 0)) x.Lap += offset; // 0 = out lap
    }

    private static void Emit(ActiveSession s, List<TelemetryBatch> output, bool completed, DateTimeOffset now)
    {
        var batch = Cut(s, completed, now);
        if (s.Info.Track.Length > 0) output.Add(batch);
        else if (!completed) s.Held.Add(batch);
        // else: the session ended and the track was never recognised. Nothing is sent under a made-up name.
    }

    private static TelemetryBatch Cut(ActiveSession s, bool completed, DateTimeOffset now)
    {
        var batch = new TelemetryBatch
        {
            BatchId = Guid.NewGuid(),
            Session = s.Info,
            Laps = [.. s.ClosedLaps],
            Samples = [.. s.Samples],
            SessionCompleted = completed,
        };
        Renumber(batch, s.LapOffset);
        s.ClosedLaps.Clear();
        s.Samples.Clear();
        s.BatchOpenedAt = now;
        return batch;
    }

    private void EndSession(List<TelemetryBatch> output, DateTimeOffset now)
    {
        var s = _session;
        if (s is null) return;
        if (s.Pending is not null) ClosePending(s, s.Pending, null);
        // Only report sessions that produced data.
        if (s.Samples.Count > 0 || s.ClosedLaps.Count > 0 || s.LastSampleAt != DateTimeOffset.MinValue)
            Emit(s, output, completed: true, now);
        if (s.First.DeferredTrack && s.Info.Track.Length > 0)
            _previous = new Ended(s.Info, s.First.SessionKey, s.CurrentLap, s.LapOffset, now);
        _session = null;
    }
}
