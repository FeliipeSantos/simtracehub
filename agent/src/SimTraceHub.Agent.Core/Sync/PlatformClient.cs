using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimTraceHub.Agent.Core.Sync;

public sealed record DevicePairing(Guid DeviceId, string DeviceName, string DeviceKey);

public enum UploadOutcome
{
    /// <summary>201 (new) or 200 (duplicate): the platform has the batch.</summary>
    Accepted,
    /// <summary>400/409: the batch will never be accepted; set aside.</summary>
    Rejected,
    /// <summary>401: device key revoked or invalid; uploads pause until the user signs in again.</summary>
    Unauthorized,
    /// <summary>Network error, 5xx or 429: retry later with backoff.</summary>
    RetryLater,
}

public sealed record UploadResult(UploadOutcome Outcome, int? StatusCode, string? Detail);

public sealed class PlatformException(string message) : Exception(message);

/// <summary>HTTP client for the SimTraceHub Cloud API (only the endpoints the agent needs).</summary>
public sealed class PlatformClient(HttpClient http, string appVersion)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Signs in with e-mail/password, registers this PC as a device and returns its key. The user's tokens are used
    /// only for these two calls and then revoked: the agent keeps nothing but the device key.
    /// </summary>
    /// <param name="machineId">Anonymous id of this computer: signing in again here replaces the previous device.</param>
    public async Task<DevicePairing> PairAsync(string email, string password, string deviceName, CancellationToken ct, string? machineId = null)
    {
        using var login = await Send(() => http.PostAsJsonAsync("api/v1/auth/login", new { email, password }, Json, ct));
        if (login.StatusCode == HttpStatusCode.Unauthorized) throw new PlatformException("E-mail ou senha inválidos.");
        if (login.StatusCode == HttpStatusCode.TooManyRequests) throw new PlatformException("Muitas tentativas. Aguarde um minuto.");
        await EnsureSuccess(login, ct);
        var auth = await login.Content.ReadFromJsonAsync<LoginResponse>(Json, ct) ?? throw new PlatformException("Resposta inválida.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/devices/register")
            {
                Content = JsonContent.Create(new { name = deviceName, appVersion, platform = "windows", machineId }, options: Json),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            using var reg = await Send(() => http.SendAsync(request, ct));
            if (reg.StatusCode == HttpStatusCode.Forbidden)
                throw new PlatformException("Limite de computadores do seu plano atingido. Na plataforma, use Perfil › Configurações › " +
                                            "Segurança › Desconectar todos os agentes e entre novamente aqui.");
            await EnsureSuccess(reg, ct);
            var device = await reg.Content.ReadFromJsonAsync<RegisterResponse>(Json, ct) ?? throw new PlatformException("Resposta inválida.");
            return new DevicePairing(device.Device.Id, device.Device.Name, device.DeviceKey);
        }
        finally
        {
            try
            {
                using var _ = await http.PostAsJsonAsync("api/v1/auth/logout", new { refreshToken = auth.RefreshToken }, Json, ct);
            }
            catch (HttpRequestException)
            {
                // Best effort: the refresh token also expires on its own.
            }
        }
    }

    /// <summary>Revokes this device on the platform (sign out). Best effort: false when the platform cannot be reached.</summary>
    public async Task<bool> RevokeSelfAsync(string deviceKey, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/devices/current/revoke");
            request.Headers.Authorization = new AuthenticationHeaderValue("Device", deviceKey);
            using var res = await http.SendAsync(request, ct);
            return res.IsSuccessStatusCode || res.StatusCode == HttpStatusCode.Unauthorized;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Asks whether the device key is still valid. Null when the answer says nothing about the key (e.g. a platform
    /// older than this endpoint).
    /// </summary>
    public async Task<UploadResult?> CheckAsync(string deviceKey, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/devices/current");
            request.Headers.Authorization = new AuthenticationHeaderValue("Device", deviceKey);
            request.Headers.Add("X-App-Version", appVersion);
            using var res = await http.SendAsync(request, ct);
            var status = (int)res.StatusCode;
            if (res.IsSuccessStatusCode) return new UploadResult(UploadOutcome.Accepted, status, null);
            if (res.StatusCode == HttpStatusCode.Unauthorized) return new UploadResult(UploadOutcome.Unauthorized, status, null);
            return status >= 500 ? new UploadResult(UploadOutcome.RetryLater, status, null) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new UploadResult(UploadOutcome.RetryLater, null, ex.Message);
        }
    }

    /// <summary>Uploads one queued batch (already gzip-compressed).</summary>
    public async Task<UploadResult> UploadAsync(string deviceKey, QueuedBatch batch, byte[] gzipBody, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/ingestion/batches");
        request.Headers.Authorization = new AuthenticationHeaderValue("Device", deviceKey);
        request.Headers.Add("X-Content-SHA256", batch.Sha256);
        request.Headers.Add("X-App-Version", appVersion);
        request.Content = new ByteArrayContent(gzipBody);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Content.Headers.ContentEncoding.Add("gzip");

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new UploadResult(UploadOutcome.RetryLater, null, ex.Message);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            var detail = status >= 400 ? Truncate(await response.Content.ReadAsStringAsync(ct)) : null;
            return status switch
            {
                200 or 201 => new UploadResult(UploadOutcome.Accepted, status, null),
                401 => new UploadResult(UploadOutcome.Unauthorized, status, detail),
                400 or 409 or 413 => new UploadResult(UploadOutcome.Rejected, status, detail),
                _ => new UploadResult(UploadOutcome.RetryLater, status, detail),
            };
        }
    }

    private static async Task<HttpResponseMessage> Send(Func<Task<HttpResponseMessage>> call)
    {
        try
        {
            return await call();
        }
        catch (HttpRequestException ex)
        {
            throw new PlatformException($"Não foi possível conectar à plataforma ({ex.Message}).");
        }
        catch (TaskCanceledException)
        {
            throw new PlatformException("A plataforma demorou para responder.");
        }
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(ct);
        throw new PlatformException($"Erro {(int)response.StatusCode} da plataforma. {Truncate(body)}");
    }

    private static string? Truncate(string? s) => s is null ? null : s.Length > 500 ? s[..500] : s;

    private sealed record LoginResponse(string AccessToken, string RefreshToken);

    private sealed record RegisteredDevice(Guid Id, string Name);

    private sealed record RegisterResponse(RegisteredDevice Device, string DeviceKey);
}
