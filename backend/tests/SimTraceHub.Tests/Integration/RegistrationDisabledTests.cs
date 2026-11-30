using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using SimTraceHub.Application.Identity;
using static SimTraceHub.Tests.Integration.ApiFixture;

namespace SimTraceHub.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class RegistrationDisabledTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Closed_registration_rejects_new_accounts_and_keeps_existing_logins()
    {
        var (_, existing) = await api.NewUserAsync();
        await using var closed = api.Factory.WithWebHostBuilder(b => b.UseSetting("Auth:RegistrationEnabled", "false"));
        var client = closed.CreateClient();

        // New, already registered and invalid data all get the same answer.
        foreach (var email in new[] { $"u{Guid.NewGuid():N}@example.test", existing.User.Email, "invalid" })
        {
            var res = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "IntegrationTest123", "Driver"));
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
            Assert.Contains("registration_disabled", (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetRawText());
        }

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(existing.User.Email, "IntegrationTest123"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }
}
