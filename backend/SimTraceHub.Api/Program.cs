using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using SimTraceHub.Api.Hosting;
using SimTraceHub.Application;
using SimTraceHub.Infrastructure;
using SimTraceHub.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue("Logging:PlainText", false))
    builder.Logging.AddSimpleConsole(o => o.IncludeScopes = true);
else
    builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; });

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApi(builder.Configuration);

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
    await app.Services.MigrateDatabaseAsync();

try
{
    await app.Services.ApplyCatalogNamesAsync();
}
catch (Exception ex)
{
    // Only display names: never a reason not to start (e.g. migrations applied later by hand).
    app.Logger.LogWarning(ex, "Could not update catalog names");
}

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRequestDecompression();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// API docs only in development (or when explicitly enabled): the API is consumed by the agent and the web BFF only.
if (app.Configuration.GetValue("OpenApi:Enabled", app.Environment.IsDevelopment()))
{
    app.MapOpenApi("/openapi/{documentName}.json");
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "SimTraceHub Cloud API v1");
        o.RoutePrefix = "swagger";
    });
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.MapControllers();

app.Run();

/// <summary>Entry point marker for integration tests (WebApplicationFactory).</summary>
public partial class Program;
