using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SimTraceHub.Api.Auth;
using SimTraceHub.Application.Common;
using SimTraceHub.Infrastructure.Persistence;
using SimTraceHub.Infrastructure.Security;

namespace SimTraceHub.Api.Hosting;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Ingestion = "ingestion";
}

public static class ApiSetup
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, HttpCurrentActor>();

        services.AddControllers().AddJsonOptions(o =>
        {
            o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
            o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        });

        services.AddProblemDetails();
        services.AddExceptionHandler<AppExceptionHandler>();
        services.AddRequestDecompression();

        AddAuth(services, configuration);
        AddRateLimiting(services, configuration);

        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        services.AddOpenApi("v1", o =>
        {
            o.AddDocumentTransformer((doc, _, _) =>
            {
                doc.Info = new OpenApiInfo
                {
                    Title = "SimTraceHub Cloud API",
                    Version = "v1",
                    Description = "Telemetry ingestion and analysis API. Web users authenticate with a JWT (Bearer); " +
                                  "SimTraceHub Desktop authenticates with 'Authorization: Device <key>'.",
                };
                doc.Components ??= new OpenApiComponents();
                doc.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                doc.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                    Description = "Access token from /api/v1/auth/login",
                };
                doc.Components.SecuritySchemes["DeviceKey"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = "X-Device-Key",
                    Description = "Device key from /api/v1/devices/register",
                };
                doc.Security ??= [];
                doc.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
                doc.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("DeviceKey", doc)] = [] });
                return Task.CompletedTask;
            });
        });

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Running behind the compose network / reverse proxy only.
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        return services;
    }

    private static void AddAuth(IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(AuthSchemes.User)
            .AddJwtBearer(AuthSchemes.User)
            .AddScheme<AuthenticationSchemeOptions, DeviceKeyAuthenticationHandler>(AuthSchemes.Device, _ => { });

        // Resolved lazily from JwtOptions so the signing key always comes from the final configuration (env, secrets).
        services.AddOptions<JwtBearerOptions>(AuthSchemes.User).Configure<IOptions<JwtOptions>>((o, jwtOptions) =>
        {
            var jwt = jwtOptions.Value;
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = jwt.GetKey(),
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = AppClaims.UserId,
                RoleClaimType = AppClaims.Role,
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.User, p => p.AddAuthenticationSchemes(AuthSchemes.User).RequireAuthenticatedUser()
                .RequireClaim(AppClaims.TokenType, AppClaims.UserTokenType))
            .AddPolicy(Policies.Device, p => p.AddAuthenticationSchemes(AuthSchemes.Device).RequireAuthenticatedUser()
                .RequireClaim(AppClaims.DeviceId))
            .AddPolicy(Policies.UserOrDevice, p => p.AddAuthenticationSchemes(AuthSchemes.User, AuthSchemes.Device)
                .RequireAuthenticatedUser());
    }

    private static void AddRateLimiting(IServiceCollection services, IConfiguration configuration)
    {
        var authPerMinute = configuration.GetValue("RateLimiting:AuthPerMinute", 20);
        var ingestionPerMinute = configuration.GetValue("RateLimiting:IngestionPerMinute", 240);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicies.Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy(RateLimitPolicies.Ingestion, ctx => RateLimitPartition.GetTokenBucketLimiter(
                ctx.User.FindFirst(AppClaims.DeviceId)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = ingestionPerMinute,
                    TokensPerPeriod = ingestionPerMinute,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                }));
        });
    }
}

internal sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database unreachable");
}
