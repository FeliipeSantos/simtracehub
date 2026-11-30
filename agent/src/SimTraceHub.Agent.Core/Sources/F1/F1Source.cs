using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.F1;

/// <summary>
/// EA SPORTS F1 25 over UDP (in-game: Settings → Telemetry → UDP Telemetry On, port 20777, broadcast off).
/// Accepts packets from this PC and, when configured, from one console of the local network; everything else is
/// dropped. One origin at a time: while one is sending, the other is ignored, so two games never share a session.
/// "Connected" means packets arrived in the last few seconds.
/// </summary>
public sealed class F1Source : ITelemetrySource
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private readonly int _port;
    private readonly IReadOnlyList<int> _forwardPorts;
    private UdpClient? _forward;
    private readonly IPAddress? _console;
    private readonly bool _pc;
    /// <summary>Origin being recorded, and when the other one was last ignored because of it.</summary>
    private Origin _active;
    private DateTimeOffset _blockedAt = DateTimeOffset.MinValue;

    private enum Origin { None, Pc, Console }
    private readonly F1Parser _parser = new();
    private DateTimeOffset _consoleAt = DateTimeOffset.MinValue;
    private DateTimeOffset _ignoredAt = DateTimeOffset.MinValue;
    private IPAddress? _ignored;
    private readonly ConcurrentQueue<TelemetryFrame> _frames = new();
    private readonly object _gate = new();
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private TelemetryFrame? _latest;

    /// <param name="forwardPorts">Local ports that get a copy of every packet (other telemetry apps).</param>
    /// <param name="console">The only other machine whose packets are accepted.</param>
    /// <param name="pc">Accept the game running on this PC.</param>
    public F1Source(int port = 20777, IReadOnlyList<int>? forwardPorts = null, IPAddress? console = null, bool pc = true)
    {
        _pc = pc;
        _console = console;
        _port = port;
        _forwardPorts = (forwardPorts ?? []).Where(p => p is > 0 and <= 65535 && p != port).Distinct().ToList();
    }

    public string Code => "f1-25";
    public string DisplayName => "EA SPORTS F1 25 / 26";
    public bool IsConnected { get; private set; }

    /// <summary>Last socket error (e.g. port already in use by another telemetry app).</summary>
    public string? ListenError { get; private set; }

    /// <summary>Starts listening (idempotent). Called by the engine at startup, independently of TryConnect.</summary>
    public void StartListening()
    {
        lock (_gate)
        {
            if (_udp is not null) return;
            try
            {
                var udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
                _udp = udp;
                ListenError = null;
            }
            catch (SocketException ex)
            {
                ListenError = ex.Message;
                return;
            }
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ReceiveLoop(_udp, _cts.Token));
        }
    }

    private async Task ReceiveLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await udp.ReceiveAsync(ct);
                if (!Accept(result.RemoteEndPoint.Address, result.Buffer, DateTimeOffset.UtcNow, out var frame)) continue;
                Forward(result.Buffer);
                if (frame is not null)
                {
                    _frames.Enqueue(frame);
                    while (_frames.Count > 240) _frames.TryDequeue(out _);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                await Task.Delay(200, CancellationToken.None);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    /// <summary>Re-sends the packet to the configured local ports. Best effort: a closed port never stops the capture.</summary>
    private void Forward(byte[] packet)
    {
        if (_forwardPorts.Count == 0) return;
        try
        {
            _forward ??= new UdpClient(AddressFamily.InterNetwork);
            foreach (var port in _forwardPorts) _forward.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, port));
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
        }
    }

    private static readonly Lazy<HashSet<IPAddress>> LocalAddresses = new(() =>
    {
        try
        {
            return Dns.GetHostAddresses(Dns.GetHostName()).ToHashSet();
        }
        catch
        {
            return [];
        }
    });

    /// <summary>
    /// Reads a packet of this PC or of the configured console. Remembers who else is sending, to help the user set the
    /// address. False when the packet must be ignored.
    /// </summary>
    internal bool Accept(IPAddress sender, byte[] packet, DateTimeOffset now, out TelemetryFrame? frame)
    {
        frame = null;
        var origin = IPAddress.IsLoopback(sender) || IsLocalAddress(sender) ? Origin.Pc
            : sender.Equals(_console) ? Origin.Console : Origin.None;
        lock (_parser)
        {
            if (origin == Origin.None)
            {
                if (Config.PlatformAddress.IsPrivate(sender)) (_ignored, _ignoredAt) = (sender, now);
                return false;
            }
            if (origin == Origin.Pc && !_pc) return false;
            if (origin == Origin.Console) _consoleAt = now;
            if (_active != Origin.None && origin != _active && now - _parser.LastPacketAt < Timeout)
            {
                _blockedAt = now;
                return false;
            }

            var before = _parser.LastPacketAt;
            frame = _parser.Accept(packet, now);
            // Only telemetry of the game takes the turn, not whatever else reaches the port.
            if (_parser.LastPacketAt != before) _active = origin;
            return true;
        }
    }

    /// <summary>What the settings page shows about the console. Empty when there is nothing to say.</summary>
    public string ConsoleStatus()
    {
        lock (_parser)
        {
            var recent = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(6);
            if (_blockedAt > recent)
                return _active == Origin.Pc
                    ? "PC e console estão enviando ao mesmo tempo. Gravando o PC; o console está sendo ignorado."
                    : "PC e console estão enviando ao mesmo tempo. Gravando o console; o PC está sendo ignorado.";
            if (_console is not null && _consoleAt > recent)
                return _parser.LastPacketAt > recent
                    ? "Recebendo dados do console."
                    : "O console está enviando dados em um formato não reconhecido. No jogo, use o formato UDP 2025 ou 2026.";
            if (_ignoredAt > recent)
                return _console is null
                    ? $"Há dados chegando de {_ignored}. Se for o seu console, ligue F1 25 / 26 no console e informe esse IP."
                    : $"Há dados chegando de {_ignored}, mas o IP informado é {_console}.";
            return _console is null ? string.Empty : "Aguardando dados do console.";
        }
    }

    private static bool IsLocalAddress(IPAddress address) => LocalAddresses.Value.Contains(address);

    private bool RecentlyActive()
    {
        lock (_parser) return DateTimeOffset.UtcNow - _parser.LastPacketAt < Timeout;
    }

    public bool TryConnect()
    {
        StartListening();
        IsConnected = RecentlyActive();
        return IsConnected;
    }

    /// <summary>Returns the oldest buffered frame (keeps order), the last one again if none arrived, or null after a timeout.</summary>
    public TelemetryFrame? Read()
    {
        if (_frames.TryDequeue(out var frame))
        {
            _latest = frame;
            return frame;
        }
        if (!RecentlyActive())
        {
            Disconnect();
            return null;
        }
        return _latest;
    }

    public void Disconnect()
    {
        IsConnected = false;
        _latest = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _cts?.Cancel();
            _udp?.Dispose();
            _udp = null;
            _forward?.Dispose();
            _forward = null;
        }
    }
}
