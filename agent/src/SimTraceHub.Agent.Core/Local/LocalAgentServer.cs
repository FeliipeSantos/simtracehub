using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SimTraceHub.Agent.Core.Local;

/// <summary>What the local page shows.</summary>
public sealed record LocalAgentState(
    bool Paired,
    bool Connected,
    string StatusText,
    string? AccountEmail,
    string ApiBaseUrl,
    string WebBaseUrl,
    string Version,
    string? CurrentGame,
    IReadOnlyList<GameToggle> Games,
    int F1UdpPort,
    IReadOnlyList<int> F1ForwardPorts,
    string? F1Error,
    string? F1ConsoleIp = null,
    string? F1ConsoleStatus = null,
    IReadOnlyList<string>? PcAddresses = null,
    string? Gt7Status = null);

public sealed record GameToggle(string Code, string Name, bool Enabled);

/// <param name="F1ConsoleIp">Empty clears it; null leaves it as it is.</param>
public sealed record LocalSettingsUpdate(Dictionary<string, bool>? Games, int? F1UdpPort, List<int>? F1ForwardPorts, string? F1ConsoleIp = null);

/// <summary>Implemented by the tray app: the server only translates HTTP into these calls.</summary>
public interface IAgentController
{
    LocalAgentState GetState();

    /// <returns>Null on success, else a message for the user.</returns>
    Task<string?> SignInAsync(string email, string password, string? apiBaseUrl, CancellationToken ct);

    void SignOut();

    /// <returns>Null on success, else a message for the user.</returns>
    string? UpdateSettings(LocalSettingsUpdate update);
}

/// <summary>
/// Small HTTP server on localhost used to sign in and configure the agent from the browser.
/// Only this PC can reach it (loopback), every call needs the random token created at start (it is in the URL the
/// agent opens), and the Host header must be the loopback address (blocks DNS rebinding). The password goes from the
/// page to this process and then only to the platform; it is never stored.
/// </summary>
public sealed class LocalAgentServer : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaxBodyBytes = 16 * 1024;

    private readonly IAgentController _controller;
    private readonly Action<string, Exception?> _logError;
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();

    public LocalAgentServer(IAgentController controller, Action<string, Exception?> logError, int port = 0)
    {
        _controller = controller;
        _logError = logError;
        Port = port == 0 ? FreePort() : port;
        Token = Guid.NewGuid().ToString();
        // "localhost" prefixes do not need administrator rights (URL ACL) on Windows.
        _listener.Prefixes.Add($"http://localhost:{Port}/");
    }

    public int Port { get; }
    public string Token { get; }

    /// <summary>Page to open in the browser.</summary>
    public string Url => $"http://localhost:{Port}/?token={Token}";

    public void Start()
    {
        _listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync();
            }
            catch (Exception) when (_cts.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }
            catch (HttpListenerException ex)
            {
                _logError("Local server accept failed", ex);
                continue;
            }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.Headers["Referrer-Policy"] = "no-referrer";

            if (!IsLoopbackHost(req) || !IPAddress.IsLoopback(req.RemoteEndPoint.Address))
            {
                await Text(res, 403, "Forbidden");
                return;
            }

            var path = req.Url?.AbsolutePath ?? "/";
            if (req.HttpMethod == "GET" && path is "/" or "/login")
            {
                if (req.QueryString["token"] != Token)
                {
                    await Html(res, 403, LocalAgentPage.Expired);
                    return;
                }
                res.Headers["Content-Security-Policy"] =
                    "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
                await Html(res, 200, LocalAgentPage.Html);
                return;
            }

            if (!path.StartsWith("/api/", StringComparison.Ordinal))
            {
                await Text(res, 404, "Not found");
                return;
            }
            // API calls carry the token in a custom header: a page from another site cannot send it (no CORS here).
            if (req.Headers["X-Agent-Token"] != Token)
            {
                await Text(res, 403, "Forbidden");
                return;
            }

            switch (req.HttpMethod, path)
            {
                case ("GET", "/api/state"):
                    await JsonOut(res, 200, _controller.GetState());
                    break;
                case ("POST", "/api/login"):
                {
                    var body = await ReadJson<LoginBody>(req);
                    if (body is null || string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrEmpty(body.Password))
                    {
                        await JsonOut(res, 400, new { error = "Informe e-mail e senha." });
                        break;
                    }
                    var error = await _controller.SignInAsync(body.Email.Trim(), body.Password, body.ApiBaseUrl, _cts.Token);
                    if (error is null) await JsonOut(res, 200, _controller.GetState());
                    else await JsonOut(res, 400, new { error });
                    break;
                }
                case ("POST", "/api/logout"):
                    _controller.SignOut();
                    await JsonOut(res, 200, _controller.GetState());
                    break;
                case ("POST", "/api/settings"):
                {
                    var body = await ReadJson<LocalSettingsUpdate>(req);
                    var error = body is null ? "Configuração inválida." : _controller.UpdateSettings(body);
                    if (error is null) await JsonOut(res, 200, _controller.GetState());
                    else await JsonOut(res, 400, new { error });
                    break;
                }
                default:
                    await Text(res, 404, "Not found");
                    break;
            }
        }
        catch (Exception ex)
        {
            _logError("Local server request failed", ex);
            try
            {
                await JsonOut(res, 500, new { error = "Erro inesperado no agent." });
            }
            catch
            {
                // Response already started or client gone.
            }
        }
        finally
        {
            try
            {
                res.Close();
            }
            catch
            {
            }
        }
    }

    private sealed record LoginBody(string? Email, string? Password, string? ApiBaseUrl);

    private bool IsLoopbackHost(HttpListenerRequest req)
    {
        var host = req.Headers["Host"] ?? string.Empty;
        return host == $"localhost:{Port}" || host == $"127.0.0.1:{Port}";
    }

    private static async Task<T?> ReadJson<T>(HttpListenerRequest req)
    {
        if (req.ContentLength64 > MaxBodyBytes) return default;
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        var buffer = new char[MaxBodyBytes + 1];
        var read = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
        if (read > MaxBodyBytes) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(new string(buffer, 0, read), Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static Task JsonOut(HttpListenerResponse res, int status, object value) =>
        Write(res, status, "application/json; charset=utf-8", JsonSerializer.Serialize(value, Json));

    private static Task Html(HttpListenerResponse res, int status, string html) => Write(res, status, "text/html; charset=utf-8", html);

    private static Task Text(HttpListenerResponse res, int status, string text) => Write(res, status, "text/plain; charset=utf-8", text);

    private static async Task Write(HttpListenerResponse res, int status, string contentType, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        res.StatusCode = status;
        res.ContentType = contentType;
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _listener.Stop();
            _listener.Close();
        }
        catch (ObjectDisposedException)
        {
        }
        _cts.Dispose();
    }
}
