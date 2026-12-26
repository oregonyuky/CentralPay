using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CentralPay.Api;
using CentralPay.Api.Endpoints;
using CentralPay.Api.Infrastructure;
using CentralPay.Application;
using CentralPay.Application.Abstractions;
using CentralPay.Infrastructure;
using CentralPay.Infrastructure.Identity;
using CentralPay.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
config.AddLocalDotEnv(builder.Environment);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IDataScope, UserDataScope>();
builder.Services.AddScoped<IPasswordVerifier, IdentityPasswordVerifier>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
});

// Identity com cookie de sessão; ticket armazenado no servidor (RF-002/003, RNF-01/02).
builder.Services
    .AddIdentity<AppUser, IdentityRole<Guid>>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 10;
        o.Password.RequiredUniqueChars = 4;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    // Substitui o provedor "Default" (recuperação de senha) por um que usa o IClock da aplicação.
    .AddTokenProvider<ClockTokenProvider<AppUser>>(TokenOptions.DefaultProvider)
    .AddClaimsPrincipalFactory<AppClaimsFactory>();

builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
builder.Services.AddSingleton<DbTicketStore>();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "cp.session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = config.GetValue("Auth:SecureCookies", !builder.Environment.IsDevelopment())
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Problems.WriteAsync(ctx.HttpContext, 401, "NAO_AUTENTICADO", "Sessão expirada ou inexistente. Entre novamente.");
    };
    o.Events.OnRedirectToAccessDenied = ctx => Problems.WriteAsync(ctx.HttpContext, 403, "PROIBIDO", "Operação não permitida.");
});
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<DbTicketStore>((o, store) => o.SessionStore = store);
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.Name = "cp.csrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = config.GetValue("Auth:SecureCookies", !builder.Environment.IsDevelopment())
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
});

// Rate limit de login/recuperação (RNF-02) e limite geral por titular/IP.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) => new ValueTask(Problems.WriteAsync(ctx.HttpContext, 429, "MUITAS_REQUISICOES", "Muitas tentativas em pouco tempo. Aguarde um minuto e tente novamente."));
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue("RateLimit:AuthPerMinute", 10), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.Identity?.IsAuthenticated == true ? "u:" + http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value : "ip:" + http.Connection.RemoteIpAddress,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue("RateLimit:GlobalPerMinute", 600), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    foreach (var proxy in (config["ReverseProxy:KnownProxies"] ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (IPAddress.TryParse(proxy, out var ip))
        {
            o.KnownProxies.Add(ip);
        }
    }

    if (config.GetValue("ReverseProxy:TrustPrivateNetworks", false))
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
    }
});

builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = config.GetValue<long>("Documents:MaxBytes", 10 * 1024 * 1024) + (64 * 1024);
});
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = config.GetValue<long>("Documents:MaxBytes", 10 * 1024 * 1024) + (256 * 1024));

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Services.AddOpenApi();

var app = builder.Build();
// Resolve os provedores já na partida: provedor simulado fora de Development falha aqui, não na primeira tela.
var invoiceProviders = app.Services.GetServices<CentralPay.Application.Integrations.IInvoiceProvider>().Select(p => p.Info.Key).ToList();
app.Logger.LogInformation("Provedores de faturas: {Providers}.", invoiceProviders.Count == 0 ? "nenhum contratado" : string.Join(", ", invoiceProviders));
CentralPay.Infrastructure.Services.PluggyStartup.Log(app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<CentralPay.Infrastructure.Services.PluggyOptions>>().Value, app.Logger);
CentralPay.Application.Integrations.GmailStartup.Log(
    app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<CentralPay.Application.Integrations.GmailOptions>>().Value,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CentralPay.Gmail"),
    needsRedirect: true);

// Comandos administrativos: "migrate" (tarefa de release) e "seed-demo" (dados fictícios opt-in).
if (args.Length > 0 && args[0] is "migrate" or "seed-demo")
{
    return await Commands.RunAsync(app, args);
}

if (config.GetValue("Database:MigrateOnStartup", false))
{
    await Commands.MigrateAsync(app.Services);
}

app.UseForwardedHeaders();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<CsrfMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json");
}

// Health público com status mínimo; prontidão verifica o banco sem expor detalhes.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false, ResponseWriter = HealthWriter.Minimal });
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready"), ResponseWriter = HealthWriter.Minimal });

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints();
api.MapDomainEndpoints();
api.MapFallback(() => Results.Problem(statusCode: 404, title: "Rota não encontrada."));

await app.RunAsync();
return 0;

/// <summary>Ponto de entrada acessível aos testes de integração (WebApplicationFactory).</summary>
public partial class Program
{
}

namespace CentralPay.Api
{
    public sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
    }

    public static class HealthWriter
    {
        public static Task Minimal(HttpContext ctx, HealthReport report)
        {
            ctx.Response.ContentType = "application/json";
            return ctx.Response.WriteAsJsonAsync(new { status = report.Status.ToString() });
        }
    }

    public static class Commands
    {
        public static async Task<int> RunAsync(WebApplication app, string[] args)
        {
            if (args[0] == "migrate")
            {
                await MigrateAsync(app.Services);
                Console.WriteLine("Migrations aplicadas.");
                return 0;
            }

            if (app.Environment.IsProduction())
            {
                Console.Error.WriteLine("seed-demo é bloqueado em produção.");
                return 2;
            }

            await MigrateAsync(app.Services);
            await DemoSeeder.SeedAsync(app.Services, app.Configuration);
            return 0;
        }

        public static async Task MigrateAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var db = ActivatorUtilities.CreateInstance<AppDbContext>(
                scope.ServiceProvider,
                new SystemDataScope());
            await db.Database.MigrateAsync();
        }
    }
}
