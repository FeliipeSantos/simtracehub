using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using SimTraceHub.Agent.Core.Model;

namespace SimTraceHub.Agent.Core.Sources.Gt7;

/// <summary>
/// Gran Turismo 7 on a PlayStation of the local network. The console only sends telemetry to who keeps asking for it: a
/// one-byte heartbeat to UDP 33739, answered on 33740. Packets from any other address are dropped.
/// </summary>
public sealed class Gt7Source : ITelemetrySource
{
    private const int ConsolePort = 33739;
    private const int LocalPort = 33740;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1.5);

    private readonly IPAddress? _console;
    private readonly int _consolePort;
    private readonly int _localPort;
    private readonly Gt7Tracker _tracker;
    private readonly ConcurrentQueue<TelemetryFrame> _frames = new();
    private readonly object _gate = new();
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private TelemetryFrame? _latest;
    private DateTimeOffset _packetAt = DateTimeOffset.MinValue;
    private DateTimeOffset _unreadableAt = DateTimeOffset.MinValue;
    private int _lastId = int.MinValue;
    private string? _listenError;

    public Gt7Source(IPAddress? console, int consolePort = ConsolePort, int localPort = LocalPort, Action<string>? log = null)
    {
        _tracker = new Gt7Tracker(log);
        _console = console;
        _consolePort = consolePort;
        _localPort = localPort;
    }

    public string Code => "gt7";
    public string DisplayName => "Gran Turismo 7";
    public bool IsConnected { get; private set; }

    public void StartListening()
    {
        if (_console is null) return;
        lock (_gate)
        {
            if (_udp is not null) return;
            try
            {
                var udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, _localPort));
                _udp = udp;
                _listenError = null;
            }
            catch (SocketException ex)
            {
                _listenError = ex.Message;
                return;
            }
            _cts = new CancellationTokenSource();
            var (client, ct) = (_udp, _cts.Token);
            _ = Task.Run(() => HeartbeatLoop(client, ct));
            _ = Task.Run(() => ReceiveLoop(client, ct));
        }
    }

    private async Task HeartbeatLoop(UdpClient udp, CancellationToken ct)
    {
        var target = new IPEndPoint(_console!, _consolePort);
        byte[] beat = [Gt7Packet.Heartbeat];
        var silent = 0;
        while (!ct.IsCancellationRequested)
        {
            // No answer for a while (console off, or a game version without this format): try the other format.
            silent = Receiving() ? 0 : silent + 1;
            if (silent >= 4) (beat[0], silent) = (beat[0] == Gt7Packet.Heartbeat ? Gt7Packet.LegacyHeartbeat : Gt7Packet.Heartbeat, 0);
            try
            {
                await udp.SendAsync(beat, target, ct);
            }
            catch (SocketException)
            {
                // Console off or network down: keep asking.
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            try
            {
                await Task.Delay(HeartbeatInterval, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ReceiveLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await udp.ReceiveAsync(ct);
                if (!result.RemoteEndPoint.Address.Equals(_console)) continue;
                Accept(result.Buffer);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                await Task.Delay(200, CancellationToken.None);
            }
        }
    }

    private void Accept(byte[] datagram)
    {
        lock (_gate)
        {
            if (!Gt7Packet.TryRead(datagram, out var p))
            {
                _unreadableAt = DateTimeOffset.UtcNow;
                return;
            }
            _packetAt = DateTimeOffset.UtcNow;
            // Late or repeated datagrams; a large step back means the game was restarted.
            if (p.Id <= _lastId && _lastId - p.Id < 600) return;
            _lastId = p.Id;
            _frames.Enqueue(_tracker.Accept(p));
            while (_frames.Count > 240) _frames.TryDequeue(out _);
        }
    }

    private bool Receiving()
    {
        lock (_gate) return DateTimeOffset.UtcNow - _packetAt < Timeout;
    }

    private bool RecentlyActive()
    {
        lock (_gate) return DateTimeOffset.UtcNow - _packetAt < Timeout;
    }

    /// <summary>What the settings page shows about GT7.</summary>
    public string Status()
    {
        if (_console is null) return "Para usar o GT7, informe o IP do console.";
        lock (_gate)
        {
            if (_listenError is not null) return $"Porta {_localPort} indisponível: {_listenError}";
            var recent = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(6);
            if (_packetAt <= recent)
                return _unreadableAt > recent
                    ? "O GT7 está enviando dados em um formato não reconhecido."
                    : "Aguardando o GT7 no console.";
            return _tracker.State switch
            {
                Gt7TrackState.Known => $"Gravando. Pista: {_tracker.TrackName}.{LastLap()}",
                Gt7TrackState.Identifying => "Reconhecendo a pista: complete uma volta. Os dados ficam guardados até lá.",
                Gt7TrackState.Unknown => "Pista não reconhecida: esta sessão não será enviada.",
                _ => "Conectado. Entre na pista.",
            };
        }
    }

    private string LastLap() => _tracker.LastLapMs is not { } ms ? string.Empty
        : $" Última volta: {TimeSpan.FromMilliseconds(ms):m\\:ss\\.fff}{(_tracker.LastLapValid == false ? " (não valeu)" : string.Empty)}.";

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
        }
    }
}
