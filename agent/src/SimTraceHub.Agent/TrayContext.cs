using System.Diagnostics;
using SimTraceHub.Agent.Core;
using SimTraceHub.Agent.Core.Config;
using SimTraceHub.Agent.Core.Local;
using SimTraceHub.Agent.Core.Sources;
using SimTraceHub.Agent.Core.Sources.Ams2;
using SimTraceHub.Agent.Core.Sources.F1;
using SimTraceHub.Agent.Core.Sources.Gt7;
using SimTraceHub.Agent.Core.Sources.IRacing;
using SimTraceHub.Agent.Core.Sources.Kunos;
using SimTraceHub.Agent.Core.Sources.R3E;
using SimTraceHub.Agent.Core.Sync;

namespace SimTraceHub.Agent;

/// <summary>
/// Tray icon + menu. Owns the engine and the local page server; the agent has no window of its own: signing in and
/// settings happen in the browser (<see cref="LocalAgentServer"/>).
/// </summary>
internal sealed class TrayContext : ApplicationContext, IAgentController
{
    /// <summary>Games the agent captures, in the order shown on the settings page.</summary>
    private static readonly (string Code, string Name)[] Games =
    [
        ("ams2", "Automobilista 2"),
        ("ac", "Assetto Corsa"),
        ("acc", "Assetto Corsa Competizione"),
        ("iracing", "iRacing"),
        ("r3e", "RaceRoom"),
        (AgentSettings.F1Pc, "F1 25 / 26"),
        (AgentSettings.F1Console, "F1 25 / 26"),
        ("gt7", "Gran Turismo 7"),
    ];

    private const int MaxForwardPorts = 5;

    private readonly SettingsStore _store;
    private readonly AgentLog _log;
    private readonly AgentSettings _settings;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Icon _iconConnected;
    private readonly Icon _iconDisconnected;
    /// <summary>Hidden control used to run work on the UI thread from the local server's threads.</summary>
    private readonly Control _ui = new();
    private readonly LocalAgentServer _server;
    private AgentEngine _engine;
    private HttpClient _http;
    private string? _deviceKey;

    public TrayContext(SettingsStore store, AgentLog log, bool startMinimized)
    {
        _store = store;
        _log = log;
        _settings = store.Load();
        _settings.SplitF1Console();
        _settings.UsePlatformIfSignedOut(SignInPlatform());
        _deviceKey = store.ReadDeviceKey(_settings);
        _ui.CreateControl();

        _iconConnected = Icons.Create(Icons.Connected);
        _iconDisconnected = Icons.Create(Icons.Disconnected);

        _autoStartItem = new ToolStripMenuItem("Iniciar com o Windows", null, (_, _) => ToggleAutoStart()) { Checked = SafeAutoStartEnabled() };
        var menu = new ContextMenuStrip { Renderer = new TrayMenuRenderer() };
        menu.Items.Add("Painel…", null, (_, _) => OpenWeb());
        menu.Items.Add("Entrar…", null, (_, _) => OpenLocalPage());
        menu.Items.Add(_autoStartItem);
        menu.Items.Add("Sair", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconDisconnected, Text = "SimTraceHub Agent", Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => OpenLocalPage();
        _tray.BalloonTipClicked += (_, _) => OpenLocalPage();

        (_engine, _http) = CreateEngine();
        _engine.Start();

        _server = new LocalAgentServer(this, (message, ex) => _log.Error(message, ex));
        _server.Start();

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => RefreshTray();
        _timer.Start();
        RefreshTray();

        if (!_settings.IsPaired || _deviceKey is null)
        {
            // First run (or key unreadable): open the sign-in page in the browser.
            if (!startMinimized) BeginInvokeOnUi(OpenLocalPage);
            else _tray.ShowBalloonTip(5000, "SimTraceHub Agent", "Clique aqui para entrar na sua conta e enviar a telemetria.", ToolTipIcon.Info);
        }
        else if (!startMinimized)
        {
            _tray.ShowBalloonTip(3000, "SimTraceHub Agent", "Rodando em segundo plano. A telemetria é capturada automaticamente.", ToolTipIcon.Info);
        }
    }

    private (AgentEngine, HttpClient) CreateEngine()
    {
        var http = new HttpClient { BaseAddress = new Uri(EnsureSlash(_settings.ApiBaseUrl)), Timeout = TimeSpan.FromSeconds(30) };
        var client = new PlatformClient(http, Program.Version);
        var queue = new BatchQueue(Path.Combine(Program.DataDirectory, "queue"));
        var uploader = new Uploader(queue, client, () => _deviceKey, _log.Warn);

        // Developer mode (SIMTRACEHUB_DEVSIM=1): accept the synthetic AMS2 memory published by SimTraceHubDevSim.
        var devSim = Environment.GetEnvironmentVariable("SIMTRACEHUB_DEVSIM") == "1";
        if (devSim) _log.Warn("Developer simulator mode enabled (SIMTRACEHUB_DEVSIM=1)");
        var console = ConsoleAddress.TryParse(_settings.F1ConsoleIp, out var address) ? address : null;
        var f1Pc = !_settings.DisabledGames.Contains(AgentSettings.F1Pc);
        var f1Console = !_settings.DisabledGames.Contains(AgentSettings.F1Console);
        var all = new (string Code, Func<ITelemetrySource> Create)[]
        {
            ("ams2", () => new Ams2Source(processCheck: devSim ? () => true : null)),
            ("acc", () => new KunosSource(KunosGame.Acc)),
            ("ac", () => new KunosSource(KunosGame.Ac)),
            ("iracing", () => new IRacingSource()),
            ("r3e", () => new R3ESource()),
            (f1Pc ? AgentSettings.F1Pc : AgentSettings.F1Console, () => new F1Source(_settings.F1UdpPort, _settings.F1ForwardPorts, f1Console ? console : null, f1Pc)),
            ("gt7", () => new Gt7Source(console, log: _log.Info)),
        };
        var sources = all.Where(s => !_settings.DisabledGames.Contains(s.Code)).Select(s => s.Create()).ToArray();
        var tag = _settings.DeviceId?.ToString("N")[..8] ?? "local";
        return (new AgentEngine(sources, queue, uploader, _log, tag, _settings.SampleRateHz), http);
    }

    private void RestartEngine()
    {
        // Queued batches stay on disk and are sent by the new engine.
        _engine.Dispose();
        _http.Dispose();
        (_engine, _http) = CreateEngine();
        _engine.Start();
    }

    /// <summary>Signed in and reaching the platform.</summary>
    private bool IsConnected =>
        _deviceKey is not null && !_engine.Uploader.PausedUnauthorized && _engine.Uploader.LastResult?.Outcome != UploadOutcome.RetryLater;

    private string StatusText()
    {
        var status = _engine.Status;
        var uploader = _engine.Uploader;
        string text;
        if (_deviceKey is null)
            text = "Entre na sua conta para enviar dados";
        else if (uploader.PausedUnauthorized)
            text = "Dispositivo desconectado pela plataforma: entre novamente";
        else if (uploader.LastResult?.Outcome == UploadOutcome.RetryLater)
            text = "Sem conexão com a plataforma: tentando novamente";
        else if (status.GameName is not null)
            text = status.Driving ? $"{status.GameName}: gravando (volta {status.Lap})" : $"{status.GameName}: aguardando pista";
        else
            text = "Conectado · aguardando um jogo compatível";
        var pending = _engine.Queue.PendingCount;
        if (pending > 0) text += $" · {pending} lote(s) na fila";
        return text;
    }

    private void RefreshTray()
    {
        if (_deviceKey is not null && _engine.Uploader.PausedUnauthorized)
        {
            // Disconnected on the platform (or the account was disabled): back to signed out. Queued batches stay on disk.
            _log.Warn("Disconnected by the platform");
            ClearLocalPairing();
            _tray.ShowBalloonTip(5000, "SimTraceHub Agent", "Este computador foi desconectado pela plataforma. Clique aqui para entrar novamente.", ToolTipIcon.Warning);
            return;
        }
        _tray.Text = Truncate($"SimTraceHub Agent\n{StatusText()}", 127);
        var icon = IsConnected ? _iconConnected : _iconDisconnected;
        if (_tray.Icon != icon) _tray.Icon = icon;
    }

    // ---------------------------------------------------------------- IAgentController (called by the local page)

    public LocalAgentState GetState() => OnUi(() => new LocalAgentState(
        Paired: _deviceKey is not null,
        Connected: IsConnected,
        StatusText: StatusText(),
        AccountEmail: _settings.AccountEmail,
        ApiBaseUrl: _settings.ApiBaseUrl,
        WebBaseUrl: _settings.WebBaseUrl,
        Version: Program.Version,
        CurrentGame: _engine.Status.GameName,
        Games: Games.Select(g => new GameToggle(g.Code, g.Name, !_settings.DisabledGames.Contains(g.Code))).ToList(),
        F1UdpPort: _settings.F1UdpPort,
        F1ForwardPorts: _settings.F1ForwardPorts,
        F1Error: _engine.F1ListenError,
        F1ConsoleIp: _settings.F1ConsoleIp,
        F1ConsoleStatus: _engine.F1ConsoleStatus,
        PcAddresses: ConsoleAddress.ThisPc(),
        Gt7Status: _settings.F1ConsoleIp is null ? null : _engine.Gt7?.Status()));

    public async Task<string?> SignInAsync(string email, string password, string? apiBaseUrl, CancellationToken ct)
    {
        var address = string.IsNullOrWhiteSpace(apiBaseUrl) ? _settings.ApiBaseUrl : apiBaseUrl;
        if (!PlatformAddress.TryValidate(address, out var api, out var addressError)) return addressError;

        DevicePairing pairing;
        try
        {
            using var http = new HttpClient { BaseAddress = api, Timeout = TimeSpan.FromSeconds(20) };
            pairing = await new PlatformClient(http, Program.Version).PairAsync(email, password, Environment.MachineName, ct, MachineIdentity.Get());
        }
        catch (PlatformException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Não foi possível falar com a plataforma. Verifique a internet e o endereço da plataforma.";
        }

        OnUi(() =>
        {
            var apiChanged = !string.Equals(EnsureSlash(api.ToString()), EnsureSlash(_settings.ApiBaseUrl), StringComparison.OrdinalIgnoreCase);
            _settings.ApiBaseUrl = EnsureSlash(api.ToString());
            _settings.WebBaseUrl = PlatformAddress.WebFor(api);
            _store.StorePairing(_settings, pairing.DeviceId, pairing.DeviceName, pairing.DeviceKey, email);
            _deviceKey = pairing.DeviceKey;
            _log.Info($"Paired as device {pairing.DeviceId} ({pairing.DeviceName})");
            if (apiChanged) RestartEngine();
            _engine.Uploader.ResumeAfterPairing();
            RefreshTray();
            _tray.ShowBalloonTip(4000, "SimTraceHub Agent", "Conectado! Abra um jogo compatível e vá para a pista.", ToolTipIcon.Info);
            return true;
        });
        return null;
    }

    public void SignOut()
    {
        // Free the plan slot on the platform first (best effort: offline, the slot is reused when this PC signs in again).
        var key = OnUi(() => _deviceKey);
        if (key is not null)
        {
            using var http = new HttpClient { BaseAddress = new Uri(EnsureSlash(_settings.ApiBaseUrl)), Timeout = TimeSpan.FromSeconds(10) };
            var revoked = new PlatformClient(http, Program.Version).RevokeSelfAsync(key, CancellationToken.None).GetAwaiter().GetResult();
            if (!revoked) _log.Warn("Could not revoke the device on the platform while signing out");
        }
        ClearLocalPairing();
    }

    private void ClearLocalPairing() => OnUi(() =>
    {
        _store.ClearPairing(_settings);
        _deviceKey = null;
        _log.Info("Device unpaired");
        if (_settings.UsePlatformIfSignedOut(SignInPlatform())) RestartEngine();
        RefreshTray();
        return true;
    });

    public string? UpdateSettings(LocalSettingsUpdate update) => OnUi<string?>(() =>
    {
        var port = update.F1UdpPort ?? _settings.F1UdpPort;
        if (port is < 1024 or > 65535) return "Porta UDP do F1 inválida (use 1024 a 65535).";
        var forward = update.F1ForwardPorts ?? _settings.F1ForwardPorts;
        if (forward.Count > MaxForwardPorts) return $"Informe no máximo {MaxForwardPorts} portas de encaminhamento.";
        if (forward.Any(p => p is < 1024 or > 65535)) return "Portas de encaminhamento inválidas (use 1024 a 65535).";
        if (forward.Contains(port)) return "A porta de encaminhamento não pode ser a mesma porta UDP do F1.";
        if (update.Games is { } games && games.Keys.Any(k => Games.All(g => g.Code != k))) return "Jogo desconhecido.";

        var console = _settings.F1ConsoleIp;
        if (update.F1ConsoleIp is { } ip)
        {
            if (ip.Trim().Length == 0) console = null;
            else if (ConsoleAddress.TryParse(ip, out var address)) console = address.ToString();
            else return $"Não reconheci \"{(ip.Length > 40 ? ip[..40] + "…" : ip.Trim())}\" como IP da sua rede. Digite só os números, por exemplo 192.168.0.20.";
            if (console is not null && ConsoleAddress.ThisPc().Contains(console)) return "Esse é o IP deste PC. Informe o IP do console.";
        }

        var disabled = _settings.DisabledGames.ToHashSet();
        foreach (var (code, enabled) in update.Games ?? [])
        {
            if (enabled) disabled.Remove(code);
            else disabled.Add(code);
        }
        var changed = port != _settings.F1UdpPort || !forward.SequenceEqual(_settings.F1ForwardPorts) || !disabled.SetEquals(_settings.DisabledGames)
                      || console != _settings.F1ConsoleIp;
        if (!changed) return null;

        _settings.F1UdpPort = port;
        _settings.F1ConsoleIp = console;
        _settings.F1ForwardPorts = forward.Distinct().ToList();
        _settings.DisabledGames = Games.Select(g => g.Code).Where(disabled.Contains).ToList();
        _store.Save(_settings);
        _log.Info($"Settings changed: disabled=[{string.Join(",", _settings.DisabledGames)}] f1Port={port} forward=[{string.Join(",", _settings.F1ForwardPorts)}] console={console ?? "-"}");
        RestartEngine();
        return null;
    });

    private T OnUi<T>(Func<T> action) => _ui.InvokeRequired ? (T)_ui.Invoke(action)! : action();

    // ---------------------------------------------------------------- menu actions

    private void OpenLocalPage() => OpenUrl(_server.Url);

    private void OpenWeb() => OpenUrl(EnsureSlash(_settings.WebBaseUrl) + "dashboard");

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Error("Could not open the browser", ex);
        }
    }

    private void ToggleAutoStart()
    {
        try
        {
            AutoStart.Set(!_autoStartItem.Checked);
            _autoStartItem.Checked = AutoStart.IsEnabled();
        }
        catch (Exception ex)
        {
            _log.Error("Could not change auto start", ex);
        }
    }

    private static bool SafeAutoStartEnabled()
    {
        try
        {
            return AutoStart.IsEnabled();
        }
        catch
        {
            return false;
        }
    }

    private static void BeginInvokeOnUi(Action action)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 300 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            action();
        };
        timer.Start();
    }

    private static string SignInPlatform() =>
        PlatformAddress.ForSignIn(Environment.GetEnvironmentVariable(PlatformAddress.OverrideVariable));

    private static string EnsureSlash(string url) => url.EndsWith('/') ? url : url + "/";

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        _tray.Visible = false;
        _server.Dispose();
        _engine.Dispose();
        _http.Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _timer.Dispose();
            _ui.Dispose();
            _iconConnected.Dispose();
            _iconDisconnected.Dispose();
        }
        base.Dispose(disposing);
    }
}
