using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using SimTraceHub.Agent.Core.Local;
using SimTraceHub.Agent.Core.Sources.F1;

namespace SimTraceHub.Agent.Tests;

internal sealed class FakeController : IAgentController
{
    public bool Paired;
    public string? LastPassword;
    public LocalSettingsUpdate? LastUpdate;
    public List<int> Forward = [];

    public LocalAgentState GetState() => new(Paired, Paired, Paired ? "Conectado" : "Entre na sua conta", Paired ? "driver@example.test" : null,
        "http://localhost:5080/", "http://localhost:3000/", "0.1.0", null, [new GameToggle("acc", "Assetto Corsa Competizione", true)],
        20777, Forward, null);

    public Task<string?> SignInAsync(string email, string password, string? apiBaseUrl, CancellationToken ct)
    {
        LastPassword = password;
        if (password != "right-password") return Task.FromResult<string?>("E-mail ou senha inválidos.");
        Paired = true;
        return Task.FromResult<string?>(null);
    }

    public void SignOut() => Paired = false;

    public string? UpdateSettings(LocalSettingsUpdate update)
    {
        LastUpdate = update;
        if (update.F1ForwardPorts is { } f) Forward = f;
        return null;
    }
}

public sealed class LocalServerTests : IDisposable
{
    private readonly FakeController _controller = new();
    private readonly LocalAgentServer _server;
    private readonly HttpClient _http;

    public LocalServerTests()
    {
        _server = new LocalAgentServer(_controller, (_, _) => { });
        _server.Start();
        _http = new HttpClient { BaseAddress = new Uri($"http://localhost:{_server.Port}/") };
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
    }

    private HttpRequestMessage Api(HttpMethod method, string path, object? body = null, string? token = null)
    {
        var req = new HttpRequestMessage(method, path);
        req.Headers.Add("X-Agent-Token", token ?? _server.Token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return req;
    }

    [Fact]
    public async Task Page_needs_the_token_from_the_tray_link()
    {
        var page = await _http.GetAsync($"/?token={_server.Token}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("SimTraceHub Agent", await page.Content.ReadAsStringAsync());
        Assert.Contains("default-src 'none'", page.Headers.GetValues("Content-Security-Policy").Single());

        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GetAsync("/?token=wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.SendAsync(Api(HttpMethod.Get, "/api/state", token: "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GetAsync("/api/state")).StatusCode);
    }

    [Fact]
    public async Task Other_host_names_are_rejected()
    {
        // DNS rebinding: a page on evil.example resolving to 127.0.0.1 sends its own Host header.
        var req = Api(HttpMethod.Get, "/api/state");
        req.Headers.Host = "evil.example";
        // Refused either by the listener itself (unknown host) or by the server's own check.
        var res = await _http.SendAsync(req);
        Assert.False(res.IsSuccessStatusCode);
        Assert.DoesNotContain("paired", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sign_in_settings_and_sign_out()
    {
        var state = await (await _http.SendAsync(Api(HttpMethod.Get, "/api/state"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(state.GetProperty("paired").GetBoolean());

        var bad = await _http.SendAsync(Api(HttpMethod.Post, "/api/login", new { email = "driver@example.test", password = "wrong" }));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("E-mail ou senha inválidos.", (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _http.SendAsync(Api(HttpMethod.Post, "/api/login", new { email = "", password = "" }))).StatusCode);

        var ok = await _http.SendAsync(Api(HttpMethod.Post, "/api/login", new { email = " driver@example.test ", password = "right-password" }));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.True((await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("paired").GetBoolean());

        var saved = await _http.SendAsync(Api(HttpMethod.Post, "/api/settings",
            new { games = new Dictionary<string, bool> { ["acc"] = false }, f1ForwardPorts = new[] { 20778, 20779 } }));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.False(_controller.LastUpdate!.Games!["acc"]);
        Assert.Equal([20778, 20779], (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("f1ForwardPorts")
            .EnumerateArray().Select(e => e.GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(Api(HttpMethod.Post, "/api/logout"))).StatusCode);
        Assert.False(_controller.Paired);
    }
}

public sealed class F1ForwardingTests
{
    [Fact]
    public async Task Every_packet_is_copied_to_the_forward_ports()
    {
        static int FreeUdpPort()
        {
            using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        var gamePort = FreeUdpPort();
        using var otherApp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var forwardPort = ((IPEndPoint)otherApp.Client.LocalEndPoint!).Port;
        using var source = new F1Source(gamePort, [forwardPort]);
        source.StartListening();

        using var game = new UdpClient();
        var packet = new byte[] { 1, 2, 3, 4, 5 };
        await game.SendAsync(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, gamePort));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = await otherApp.ReceiveAsync(cts.Token);
        Assert.Equal(packet, received.Buffer);
    }
}
