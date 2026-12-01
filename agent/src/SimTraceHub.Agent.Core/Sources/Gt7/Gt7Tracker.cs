using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.Gt7;

public enum Gt7TrackState
{
    /// <summary>Not driving.</summary>
    Idle,
    /// <summary>Driving the first lap(s): the recorder holds the data until the track is known.</summary>
    Identifying,
    Known,
    /// <summary>Full laps that match no known circuit: nothing is recorded in this event.</summary>
    Unknown,
}

/// <summary>
/// Turns GT7 packets into frames. The lap distance is measured along the positions the game sends, and the track is
/// recognised from them at the end of the first complete lap.
/// </summary>
public sealed class Gt7Tracker(Action<string>? log = null)
{
    private const float Spacing = 10;
    private const float MaxStep = 60; // metres between two packets: more than this is a reset by the game
    private const int MaxFailedLaps = 3;

    private readonly List<float> _path = [];
    private readonly Gt7Laps _laps = new(log);
    private bool _started;
    private string? _sessionType;
    private long _tick;
    private int _event;
    private Gt7Packet _last;
    private bool _hasPosition;
    private float _x, _y, _z;
    private int _lap = -1;
    private float _distance;
    private bool _fullLap;
    private int _failedLaps;

    public Gt7TrackState State { get; private set; }

    /// <summary>Circuit and layout, once recognised.</summary>
    public string? TrackName { get; private set; }

    public int? LastLapMs => _laps.LastLapMs;
    public bool? LastLapValid => _laps.Valid;

    public TelemetryFrame Accept(in Gt7Packet p)
    {
        var live = p is { OnTrack: true, Paused: false, Loading: false };
        if (p.Loading || !p.OnTrack)
        {
            if (_hasPosition) _event++;
            Reset();
        }
        else if (live && p.Lap >= 0)
        {
            Move(p);
        }

        _last = p;
        // The race is over once every lap is done: the car is no longer driven by the player.
        var finished = p.LapsInRace > 0 && p.Lap > p.LapsInRace;
        return new TelemetryFrame
        {
            Simulator = "gt7",
            Track = TrackName is null ? string.Empty : Codes.Slug(TrackName),
            DeferredTrack = true,
            Car = p.CarCode > 0 ? $"car-{p.CarCode}" : "unknown",
            SessionType = _sessionType,
            SessionKey = _event.ToString(),
            IsDriving = live && !finished && p.Lap >= 0 && State != Gt7TrackState.Unknown,
            SimTick = ++_tick,
            Lap = Math.Max(0, finished ? p.LapsInRace : p.Lap),
            LastLapTimeMs = _laps.LastLapMs,
            LastLapValid = _laps.Valid,
            LastLapSectorsMs = _laps.SectorsMs,
            Distance = _fullLap ? _distance : null,
            Speed = SourceUtil.Finite(p.SpeedMs * 3.6f),
            Throttle = p.Throttle,
            Brake = p.Brake,
            Rpm = SourceUtil.Finite(p.Rpm),
            Gear = (short)p.Gear,
            PosX = p.X,
            PosY = p.Y,
            PosZ = p.Z,
            TyreTempFl = SourceUtil.TyreTemp(p.TyreFl),
            TyreTempFr = SourceUtil.TyreTemp(p.TyreFr),
            TyreTempRl = SourceUtil.TyreTemp(p.TyreRl),
            TyreTempRr = SourceUtil.TyreTemp(p.TyreRr),
            Extra = new Channels()
                .Yaw(p.YawRate)
                .Tc(p.TcsActive ? 1 : 0)
                .Fuel(p.FuelCapacity > 0 ? p.Fuel : null)
                .WheelSpeed(Wheel)
                .Values,
            // Degrees, positive to the right (as in the other games).
            Steering = float.IsFinite(p.WheelRotation) ? -p.WheelRotation * 180f / MathF.PI : null,
        };
    }

    private double Wheel(int i) => i switch { 0 => _last.WheelFl, 1 => _last.WheelFr, 2 => _last.WheelRl, _ => _last.WheelRr };

    private void Reset()
    {
        _hasPosition = false;
        _lap = -1;
        _fullLap = false;
        _failedLaps = 0;
        _path.Clear();
        TrackName = null;
        _started = false;
        _sessionType = null;
        State = Gt7TrackState.Idle;
    }

    private void Move(in Gt7Packet p)
    {
        if (State == Gt7TrackState.Idle) State = Gt7TrackState.Identifying;
        if (!_started)
        {
            _started = true;
            _laps.Reset(p);
            // Fixed for the whole event (the ghost of a time trial joins the entrants later, and races set them to -1).
            _sessionType = p switch
            {
                { LapsInRace: > 0 } or { LapsInRace: 0, Entrants: > 3 } => "race",
                { LapsInRace: 0, Entrants: >= 1 } => "time-trial",
                _ => null,
            };
            log?.Invoke($"GT7 event: laps={p.LapsInRace} entrants={p.Entrants} lap={p.Lap} -> {_sessionType ?? "unknown"}");
        }
        if (_hasPosition)
        {
            float dx = p.X - _x, dy = p.Y - _y, dz = p.Z - _z;
            var step = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            if (step > MaxStep)
            {
                // Moved by the game (back to the pits, restart): unknown distance until the next lap.
                _fullLap = false;
                _path.Clear();
            }
            else
            {
                _distance += step;
            }
        }
        (_x, _y, _z, _hasPosition) = (p.X, p.Y, p.Z, true);

        if (p.Lap != _lap)
        {
            if (State == Gt7TrackState.Identifying && p.Lap == _lap + 1 && _lap >= 0) Identify();
            // A lap is only measured from the line: not when the agent joins in the middle of it.
            _fullLap = p.Lap == _lap + 1 && _lap >= 0;
            _lap = p.Lap;
            _distance = 0;
            _laps.Line();
            _path.Clear();
        }
        _laps.Push(p, timeTrial: _sessionType == "time-trial", TrackName);
        if (State == Gt7TrackState.Identifying && (_path.Count == 0 || Far(p.X, p.Z)))
        {
            _path.Add(p.X);
            _path.Add(p.Z);
        }
    }

    private bool Far(float x, float z)
    {
        float ex = x - _path[^2], ez = z - _path[^1];
        return ex * ex + ez * ez >= Spacing * Spacing;
    }

    private void Identify()
    {
        TrackName = Gt7Circuits.Identify(_path);
        if (TrackName is not null) State = Gt7TrackState.Known;
        else if (_fullLap && ++_failedLaps >= MaxFailedLaps) State = Gt7TrackState.Unknown;
    }
}
