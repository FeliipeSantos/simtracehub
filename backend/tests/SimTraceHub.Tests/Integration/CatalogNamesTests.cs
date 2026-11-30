using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimTraceHub.Application.Common;
using SimTraceHub.Infrastructure.Persistence;

namespace SimTraceHub.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class CatalogNamesTests(ApiFixture api)
{
    [IntegrationFact]
    public async Task Gt7_entries_get_names_when_created_and_when_they_already_existed()
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogResolver>();
        async Task<string> Car(Guid id) => await db.Cars.AsNoTracking().Where(c => c.Id == id).Select(c => c.Name).SingleAsync();
        async Task<string> Track(Guid id) => await db.Tracks.AsNoTracking().Where(t => t.Id == id).Select(t => t.Name).SingleAsync();

        var (_, track, car) = await catalog.ResolveAsync("gt7", "autodromo-de-interlagos", "car-3600", default);
        Assert.Equal("Autódromo de Interlagos", await Track(track));
        Assert.Equal("Porsche 911 GT3 R (992) '22", await Car(car));
        Assert.Equal((track, car), (await catalog.ResolveAsync("gt7", "autodromo-de-interlagos", "car-3600", default)) is var r ? (r.TrackId, r.CarId) : default);

        var (_, _, unknown) = await catalog.ResolveAsync("gt7", "autodromo-de-interlagos", "car-99999", default);
        Assert.Equal("car-99999", await Car(unknown));
        var (_, _, other) = await catalog.ResolveAsync("ams2", "interlagos", "car-3600", default);
        Assert.Equal("car-3600", await Car(other));

        var (_, madrid, audi) = await catalog.ResolveAsync("f1-25", "track-42", "team-485", default);
        Assert.Equal(("Madrid", "Audi '26"), (await Track(madrid), await Car(audi)));
        await db.Cars.Where(c => c.Id == audi).ExecuteUpdateAsync(u => u.SetProperty(c => c.Name, "team-485"));
        await api.Factory.Services.ApplyCatalogNamesAsync();
        Assert.Equal("Audi '26", await Car(audi));

        // Recorded before the names existed.
        await db.Cars.Where(c => c.Id == car).ExecuteUpdateAsync(u => u.SetProperty(c => c.Name, "car-3600"));
        await db.Tracks.Where(t => t.Id == track).ExecuteUpdateAsync(u => u.SetProperty(t => t.Name, "Renamed by hand"));
        await api.Factory.Services.ApplyCatalogNamesAsync();
        Assert.Equal("Porsche 911 GT3 R (992) '22", await Car(car));
        Assert.Equal("Renamed by hand", await Track(track));
        Assert.Equal("car-3600", await Car(other));
    }
}
