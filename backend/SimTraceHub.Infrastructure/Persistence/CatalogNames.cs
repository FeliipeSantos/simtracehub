using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace SimTraceHub.Infrastructure.Persistence;

/// <summary>
/// Display names of catalog entries whose code says nothing to a person (GT7 car ids, F1 team and track ids) or lost its
/// spelling (GT7 tracks). GT7: zetetos/gt-telemetry (MIT, see agent/THIRD_PARTY.md), built by agent/tools/build_gt7_names.py.
/// F1: appendices of the "Data Output from F1 25: 2026 Season Pack" specification by EA.
/// </summary>
public static class CatalogNames
{
    private sealed record Names(Dictionary<string, string> Cars, Dictionary<string, string> Tracks);

    /// <summary>Simulator code → names.</summary>
    private static readonly Lazy<Dictionary<string, Names>> All = new(() => new()
    {
        ["gt7"] = Load("gt7-names"),
        ["f1-25"] = Load("f1-names"),
    });

    private static Names Load(string resource)
    {
        using var stream = typeof(CatalogNames).Assembly.GetManifestResourceStream(resource)!;
        return JsonSerializer.Deserialize<Names>(stream, JsonSerializerOptions.Web)!;
    }

    public static string Car(string simulator, string code) =>
        All.Value.TryGetValue(simulator, out var names) && names.Cars.TryGetValue(code, out var name) ? name : code;

    public static string Track(string simulator, string code) =>
        All.Value.TryGetValue(simulator, out var names) && names.Tracks.TryGetValue(code, out var name) ? name : code;

    /// <summary>Names the entries created before their name was known. Entries renamed by hand are left alone.</summary>
    public static async Task ApplyCatalogNamesAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var (simulator, table, names) in All.Value.SelectMany(x => new[] { (x.Key, "cars", x.Value.Cars), (x.Key, "tracks", x.Value.Tracks) }))
        {
            // The table name is one of the two constants above, never input.
#pragma warning disable EF1002, EF1003
            await db.Database.ExecuteSqlRawAsync(
                $"UPDATE {table} t SET name = n.name FROM simulators s, unnest({{0}}::text[], {{1}}::text[]) AS n(code, name) " +
                "WHERE s.code = {2} AND t.simulator_id = s.id AND t.code = n.code AND t.name = t.code",
                [names.Keys.ToArray(), names.Values.ToArray(), simulator], ct);
#pragma warning restore EF1002, EF1003
        }
    }
}
