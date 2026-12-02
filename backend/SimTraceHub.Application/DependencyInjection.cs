using Microsoft.Extensions.DependencyInjection;
using SimTraceHub.Application.Analytics;
using SimTraceHub.Application.Catalog;
using SimTraceHub.Application.Comparison;
using SimTraceHub.Application.Devices;
using SimTraceHub.Application.Identity;
using SimTraceHub.Application.Ingestion;
using SimTraceHub.Application.Processing;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Application.Subscriptions;
using SimTraceHub.Application.Telemetry;

namespace SimTraceHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<DeviceService>();
        services.AddScoped<SessionService>();
        services.AddScoped<IngestionService>();
        services.AddScoped<TelemetryQueryService>();
        services.AddScoped<LapTelemetryReader>();
        services.AddScoped<LapTelemetryPacker>();
        services.AddScoped<AnalyticsService>();
        services.AddScoped<ComparisonService>();
        services.AddScoped<SubscriptionService>();
        services.AddScoped<BatchProcessor>();
        services.AddScoped<TrackLimitsService>();
        services.AddScoped<SharedLapsService>();
        services.AddScoped<LeaderboardsService>();
        services.AddScoped<ProfileStatsService>();
        services.AddScoped<ProgressService>();
        return services;
    }
}
