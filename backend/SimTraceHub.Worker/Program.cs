using SimTraceHub.Application;
using SimTraceHub.Application.Processing;
using SimTraceHub.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; });

builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection(WorkerOptions.SectionName));
builder.Services.AddHostedService<BatchProcessingWorker>();

await builder.Build().RunAsync();

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public int BatchSize { get; set; } = 20;
    public int IdleDelaySeconds { get; set; } = 5;
}

/// <summary>
/// Polls for persisted batches and runs <see cref="BatchProcessor"/>. Simple and reliable: the database is the queue
/// (claims use FOR UPDATE SKIP LOCKED), so several worker replicas can run without a message broker.
/// </summary>
public sealed class BatchProcessingWorker(IServiceScopeFactory scopes, Microsoft.Extensions.Options.IOptions<WorkerOptions> options,
    ILogger<BatchProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Batch processing worker started");
        while (!stoppingToken.IsCancellationRequested)
        {
            var handled = 0;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<BatchProcessor>();
                handled = await processor.ProcessPendingAsync(options.Value.BatchSize, stoppingToken);
                if (handled > 0) logger.LogInformation("Processed {Count} ingestion batches", handled);
                else
                {
                    var packed = await scope.ServiceProvider.GetRequiredService<LapTelemetryPacker>().PackStaleAsync(20, stoppingToken);
                    if (packed > 0) logger.LogInformation("Packed telemetry of {Count} finished laps", packed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Worker loop failed; retrying");
            }

            // Drain quickly while there is work; otherwise wait.
            if (handled == 0)
                await Task.Delay(TimeSpan.FromSeconds(options.Value.IdleDelaySeconds), stoppingToken).ContinueWith(_ => { });
        }
    }
}
