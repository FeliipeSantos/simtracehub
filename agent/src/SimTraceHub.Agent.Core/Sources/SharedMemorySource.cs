using System.Diagnostics;
using SimTraceHub.Agent.Core.Memory;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources;

/// <summary>
/// Base for games that publish telemetry through named shared memory. Read-only access: nothing is injected into
/// the game process, so there is no impact on its frame rate beyond copying a few bytes.
/// </summary>
public abstract class SharedMemorySource : ITelemetrySource
{
    private readonly Func<string, IMemoryRegion?> _opener;
    private readonly Func<bool>? _processCheck;
    private readonly Stopwatch _sinceProcessCheck = new();
    private IMemoryRegion[]? _regions;

    /// <param name="opener">Opens a mapping by name (defaults to Windows shared memory; tests pass byte arrays).</param>
    /// <param name="processCheck">Confirms the game process is alive (mappings can outlive the game briefly).</param>
    protected SharedMemorySource(Func<string, IMemoryRegion?>? opener, Func<bool>? processCheck)
    {
        _opener = opener ?? SharedMemoryRegion.TryOpen;
        _processCheck = processCheck;
    }

    public abstract string Code { get; }
    public abstract string DisplayName { get; }
    protected abstract IReadOnlyList<string> MappingNames { get; }

    public bool IsConnected => _regions is not null;

    protected IMemoryRegion Region(int index) => _regions![index];

    public bool TryConnect()
    {
        if (_regions is not null) return true;
        if (_processCheck is not null && !_processCheck()) return false;

        var opened = new List<IMemoryRegion>();
        foreach (var name in MappingNames)
        {
            var region = _opener(name);
            if (region is null)
            {
                opened.ForEach(r => r.Dispose());
                return false;
            }
            opened.Add(region);
        }

        _regions = opened.ToArray();
        try
        {
            if (!IsCompatible())
            {
                Disconnect();
                return false;
            }
        }
        catch
        {
            Disconnect();
            return false;
        }

        _sinceProcessCheck.Restart();
        OnConnected();
        return true;
    }

    public TelemetryFrame? Read()
    {
        if (_regions is null) return null;

        if (_processCheck is not null && _sinceProcessCheck.Elapsed > TimeSpan.FromSeconds(2))
        {
            _sinceProcessCheck.Restart();
            if (!_processCheck())
            {
                Disconnect();
                return null;
            }
        }

        try
        {
            return ReadFrame();
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            Disconnect();
            return null;
        }
    }

    public void Disconnect()
    {
        if (_regions is null) return;
        foreach (var r in _regions) r.Dispose();
        _regions = null;
        OnDisconnected();
    }

    /// <summary>Checks the layout version the game publishes before trusting the offsets.</summary>
    protected virtual bool IsCompatible() => true;

    protected virtual void OnConnected() { }

    protected virtual void OnDisconnected() { }

    /// <summary>Returns the current frame. May return a frame with IsDriving=false (menus, pause, replay).</summary>
    protected abstract TelemetryFrame ReadFrame();

    public void Dispose()
    {
        Disconnect();
        GC.SuppressFinalize(this);
    }
}
