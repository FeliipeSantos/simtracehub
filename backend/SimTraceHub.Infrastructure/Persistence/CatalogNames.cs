using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace SimTraceHub.Infrastructure.Persistence;

/// <summary>
/// Display names of catalog entries whose code says nothing to a person (GT7 car ids) or lost its spelling (GT7 tracks).
/// Data from zetetos/gt-telemetry (MIT, see agent/THIRD_PARTY.md), built by agent/tools/build_gt7_names.py.
/// </summary>
public static class CatalogNames
{
    private sealed record Names(Dictionary<string, string> Cars, Dictionary<string, string> Tracks);

    private const string Simulator = "gt7";

    private static readonly Lazy<Names> Gt7 = new(() =>
    {
        using var stream = typeof(CatalogNames).Assembly.GetManifestResourceStream("gt7-names")!;
        return JsonSerializer.Deserialize<Names>(stream, JsonSerializerOptions.Web)!;
    });

    public static string Car(string simulator, string code) =>
        simulator == Simulator && Gt7.Value.Cars.TryGetValue(code, out var name) ? name : code;

    public static string Track(string simulator, string code) =>
        simulator == Simulator && Gt7.Value.Tracks.TryGetValue(code, out var name) ? name : code;

    /// <summary>Names the entries created before their name was known. Entries renamed by hand are left alone.</summary>
    public static async Task ApplyCatalogNamesAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var (table, names) in new[] { ("cars", Gt7.Value.Cars), ("tracks", Gt7.Value.Tracks) })
        {
            // The table name is one of the two constants above, never input.
#pragma warning disable EF1002, EF1003
            await db.Database.ExecuteSqlRawAsync(
                $"UPDATE {table} t SET name = n.name FROM simulators s, unnest({{0}}::text[], {{1}}::text[]) AS n(code, name) " +
                "WHERE s.code = {2} AND t.simulator_id = s.id AND t.code = n.code AND t.name = t.code",
                [names.Keys.ToArray(), names.Values.ToArray(), Simulator], ct);
#pragma warning restore EF1002, EF1003
        }
    }
}
