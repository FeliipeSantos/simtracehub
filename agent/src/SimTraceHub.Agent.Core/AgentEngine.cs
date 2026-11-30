using System.Diagnostics;
using SimTraceHub.Agent.Core.Config;
using SimTraceHub.Agent.Core.Model;
using SimTraceHub.Agent.Core.Recording;
using SimTraceHub.Agent.Core.Sources;
using SimTraceHub.Agent.Core.Sources.F1;
using SimTraceHub.Agent.Core.Sources.Gt7;
using SimTraceHub.Agent.Core.Sync;

namespace SimTraceHub.Agent.Core;

/// <summary>What the UI shows. Immutable snapshot, replaced atomically by the capture thread.</summary>
public sealed record AgentStatus
{
    public string? GameName { get; init; }
    public string? Track { get; init; }
    public string? Car { get; init; }
    public string? SessionType { get; init; }
    public bool Driving { get; init; }
    public int Lap { get; init; }
    public float? Speed { get; init; }
    public float? Throttle { get; init; }
    public float? Brake { get; init; }
    public short? Gear { get; init; }
    public float? Rpm { get; init; }
    public double SampleRate { get; init; }
    public DateTimeOffset? LastFrameAt { get; init; }
    public long SamplesRecorded { get; init; }
}

/// <summary>
/// Orchestrates detection, capture, recording and upload. The capture runs on its own background thread at
/// below-normal priority so it never competes with the game; uploads run asynchronously.
/// </summary>
public sealed class AgentEngine : IDisposable
{
    private readonly IReadOnlyList<ITelemetrySource> _sources;
    private readonly BatchQueue _queue;
    private readonly Uploader _uploader;
    private readonly AgentLog _log;
    private readonly SessionRecorder _recorder;
    private readonly int _sampleRateHz;
    private readonly CancellationTokenSource _cts = new();
    private Thread? _capture;
    private Task? _upload;
    private volatile AgentStatus _status = new();

    public AgentEngine(IReadOnlyList<ITelemetrySource> sources, BatchQueue queue, Uploader uploader, AgentLog log, string deviceTag,
        int sampleRateHz = 60, RecorderOptions? recorderOptions = null)
    {
        _sources = sources;
        _queue = queue;
        _uploader = uploader;
        _log = log;
        _sampleRateHz = Math.Clamp(sampleRateHz, 10, 120);
        _recorder = new SessionRecorder(recorderOptions ?? new RecorderOptions(), () => DateTimeOffset.UtcNow, deviceTag);
        _queue.Enqueued += _uploader.Signal;
    }

    public AgentStatus Status => _status;
    public Uploader Uploader => _uploader;
    public BatchQueue Queue => _queue;
    /// <summary>Null when GT7 is switched off.</summary>
    public Gt7Source? Gt7 => _sources.OfType<Gt7Source>().FirstOrDefault();
    public string F1ConsoleStatus => _sources.OfType<F1Source>().FirstOrDefault()?.ConsoleStatus() ?? string.Empty;
    public string? F1ListenError => _sources.OfType<F1Source>().FirstOrDefault()?.ListenError;

    public void Start()
    {
        foreach (var f1 in _sources.OfType<F1Source>()) f1.StartListening();
        Gt7?.StartListening();
        _capture = new Thread(CaptureLoop) { IsBackground = true, Name = "SimTraceHub capture", Priority = ThreadPriority.BelowNormal };
        _capture.Start();
        _upload = Task.Run(() => _uploader.RunAsync(_cts.Token));
        _log.Info($"Agent started ({_sampleRateHz} Hz). Sources: {string.Join(", ", _sources.Select(s => s.Code))}");
    }

    private void CaptureLoop()
    {
        var ct = _cts.Token;
        var interval = TimeSpan.FromSeconds(1.0 / _sampleRateHz);
        var clock = Stopwatch.StartNew();
        ITelemetrySource? active = null;
        var nextDetect = TimeSpan.Zero;
        var nextSample = TimeSpan.Zero;
        long lastTick = long.MinValue;
        long samples = 0;
        var rateWindow = Stopwatch.StartNew();
        long rateCount = 0;
        double rate = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (active is null)
                {
                    if (clock.Elapsed >= nextDetect)
                    {
                        nextDetect = clock.Elapsed + TimeSpan.FromSeconds(2);
                        active = _sources.FirstOrDefault(s => s.TryConnect());
                        if (active is not null)
                        {
                            _log.Info($"Connected to {active.DisplayName}");
                            lastTick = long.MinValue;
                        }
                        else
                        {
                            _status = new AgentStatus { SamplesRecorded = samples };
                        }
                    }
                    ct.WaitHandle.WaitOne(250);
                    continue;
                }

                var now = clock.Elapsed;
                if (now < nextSample)
                {
                    var wait = nextSample - now;
                    if (wait > TimeSpan.FromMilliseconds(2)) Thread.Sleep(wait - TimeSpan.FromMilliseconds(1));
                    else Thread.Yield();
                    continue;
                }
                nextSample += interval;
                if (nextSample < now) nextSample = now + interval; // fell behind (e.g. PC busy): do not burst

                var frame = active.Read();
                if (frame is null)
                {
                    _log.Info($"{active.DisplayName} disconnected");
                    Enqueue(_recorder.Push(null));
                    active = null;
                    continue;
                }

                // Same game update as before (game slower than our rate, or paused): nothing new to record.
                if (frame.SimTick != 0 && frame.SimTick == lastTick) continue;
                lastTick = frame.SimTick;

                Enqueue(_recorder.Push(frame));
                if (frame.IsDriving)
                {
                    samples++;
                    rateCount++;
                }

                if (rateWindow.Elapsed >= TimeSpan.FromSeconds(1))
                {
                    rate = rateCount / rateWindow.Elapsed.TotalSeconds;
                    rateCount = 0;
                    rateWindow.Restart();
                }

                _status = Snapshot(active, frame, rate, samples);
            }
            catch (Exception ex)
            {
                _log.Error("Capture loop error", ex);
                active?.Disconnect();
                active = null;
                ct.WaitHandle.WaitOne(1000);
            }
        }

        try
        {
            Enqueue(_recorder.Finish());
        }
        catch (Exception ex)
        {
            _log.Error("Could not flush the last batch", ex);
        }
    }

    private static AgentStatus Snapshot(ITelemetrySource source, TelemetryFrame f, double rate, long samples) => new()
    {
        GameName = source.DisplayName,
        Track = f.Track,
        Car = f.Car,
        SessionType = f.SessionType,
        Driving = f.IsDriving,
        Lap = f.Lap,
        Speed = f.Speed,
        Throttle = f.Throttle,
        Brake = f.Brake,
        Gear = f.Gear,
        Rpm = f.Rpm,
        SampleRate = rate,
        LastFrameAt = DateTimeOffset.UtcNow,
        SamplesRecorded = samples,
    };

    private void Enqueue(IReadOnlyList<TelemetryBatch> batches)
    {
        foreach (var batch in batches)
        {
            try
            {
                _queue.Enqueue(batch);
            }
            catch (IOException ex)
            {
                _log.Error("Could not write batch to disk", ex);
            }
        }
    }

    public void Stop()
    {
        if (_cts.IsCancellationRequested) return;
        _cts.Cancel();
        _capture?.Join(TimeSpan.FromSeconds(3));
        try
        {
            _upload?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
        }
        foreach (var s in _sources) s.Dispose();
        _log.Info("Agent stopped");
    }

    public void Dispose()
    {
        Stop();
        _cts.Dispose();
    }
}
