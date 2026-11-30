namespace SimTraceHub.Agent.Core.Sources;

/// <summary>
/// Verdict of each lap for games that report events (tyres off the track, incidents) instead of an invalid-lap flag.
/// An event spoils the lap in which it happens.
/// </summary>
internal sealed class LapVerdict
{
    private int _lap = int.MinValue;
    private bool _wholeLap;

    public int Lap => _lap;

    /// <summary>The lap being driven was spoiled.</summary>
    public bool Invalid { get; private set; }

    /// <summary>Whether the last completed lap was clean; null when it was not followed from the line.</summary>
    public bool? LastValid { get; private set; }

    public void Update(int lap, bool spoiled)
    {
        if (lap != _lap)
        {
            // An event seen is enough; a clean verdict needs the whole lap to have been watched.
            LastValid = lap == _lap + 1 ? (Invalid ? false : _wholeLap ? true : null) : null;
            _wholeLap = lap == _lap + 1;
            _lap = lap;
            Invalid = false;
        }
        Invalid |= spoiled;
    }

    public void Reset() => (_lap, _wholeLap, Invalid, LastValid) = (int.MinValue, false, false, null);
}
