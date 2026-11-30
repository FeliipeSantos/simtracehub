using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SimTraceHub.Application.Devices;
using static SimTraceHub.Tests.Integration.ApiFixture;

namespace SimTraceHub.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class DeviceReplacementTests(ApiFixture api)
{
    private async Task<DeviceRegistered> Register(HttpClient user, string name, string? machineId, HttpStatusCode expected = HttpStatusCode.Created)
    {
        var res = await user.PostAsJsonAsync("/api/v1/devices/register", new RegisterDeviceRequest(name, "1.0.0", "windows", machineId));
        Assert.Equal(expected, res.StatusCode);
        return expected == HttpStatusCode.Created ? (await res.Content.ReadFromJsonAsync<DeviceRegistered>(Json))! : null!;
    }

    private async Task<int> Active(HttpClient user) =>
        (await user.GetFromJsonAsync<List<DeviceDto>>("/api/v1/devices", Json))!.Count(d => d.Status == "active");

    [IntegrationFact]
    public async Task Signing_in_again_on_the_same_computer_replaces_its_device()
    {
        var (user, _) = await api.NewUserAsync();
        // Device of an older agent (no machine id) on the gaming PC, plus a notebook: the free plan's 2 slots.
        var legacy = await Register(user, "DESKTOP-RIG", null);
        await Register(user, "NOTEBOOK", "notebook-id");
        await Register(user, "THIRD-PC", "third-id", HttpStatusCode.Forbidden);

        // The new agent on the gaming PC replaces the legacy device (same computer name) instead of failing.
        var rig = await Register(user, "DESKTOP-RIG", "rig-id");
        Assert.Equal(2, await Active(user));
        var devices = (await user.GetFromJsonAsync<List<DeviceDto>>("/api/v1/devices", Json))!;
        Assert.Equal("revoked", devices.Single(d => d.Id == legacy.Device.Id).Status);

        // And again on the same PC: still 2 active devices.
        var again = await Register(user, "DESKTOP-RIG", "rig-id");
        Assert.Equal(2, await Active(user));

        // Signing out from the agent frees the slot; the revoked key stops working.
        var agent = api.Client();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Device", again.DeviceKey);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.PostAsync("/api/v1/devices/current/revoke", null)).StatusCode);
        Assert.Equal(1, await Active(user));
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.PostAsync("/api/v1/devices/current/revoke", null)).StatusCode);
        await Register(user, "THIRD-PC", "third-id");
        _ = rig;
    }

    [IntegrationFact]
    public async Task An_idle_agent_learns_that_every_agent_was_disconnected()
    {
        var (user, _) = await api.NewUserAsync();
        var device = await Register(user, "RIG", "rig-id");
        var agent = api.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.GetAsync("/api/v1/devices/current")).StatusCode);

        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Device", device.DeviceKey);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.GetAsync("/api/v1/devices/current")).StatusCode);

        await user.PostAsync("/api/v1/devices/revoke-all", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.GetAsync("/api/v1/devices/current")).StatusCode);
    }
}
