using CentralPay.Application;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Integrations;
using CentralPay.Infrastructure;
using CentralPay.Infrastructure.Jobs;
using CentralPay.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddLocalDotEnv(builder.Environment);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

// Worker opera em escopo de sistema explícito, com tarefas atribuídas por job (seção 3).
builder.Services.AddSingleton<IDataScope, SystemDataScope>();
builder.Services.AddSingleton<ICurrentUser, NoInteractiveUser>();
builder.Services.AddSingleton<IPasswordVerifier, NoPasswordVerifier>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<JobWorker>();

await builder.Build().RunAsync();

/// <summary>Loop do worker: agenda jobs periódicos e executa a fila com lease.</summary>
internal sealed class JobWorker(JobRunner runner, IOptions<WorkerOptions> options, IOptions<GmailOptions> gmail, IEnumerable<IInvoiceProvider> providers, IOptions<CentralPay.Infrastructure.Services.PluggyOptions> pluggy, ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lease = TimeSpan.FromMinutes(options.Value.LeaseMinutes);
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.PollIntervalSeconds));
        logger.LogInformation("Worker iniciado (intervalo {Interval}s).", interval.TotalSeconds);
        GmailStartup.Log(gmail.Value, logger, needsRedirect: false);
        var keys = providers.Select(p => p.Info.Key).ToList();
        logger.LogInformation("Provedores de faturas: {Providers}.", keys.Count == 0 ? "nenhum contratado" : string.Join(", ", keys));
        CentralPay.Infrastructure.Services.PluggyStartup.Log(pluggy.Value, logger);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await runner.ScheduleRecurringAsync(stoppingToken);
                await runner.DrainAsync(lease, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError("Falha no ciclo do worker: {Error}", ex.GetType().Name);
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

/// <summary>O worker não tem usuário interativo.</summary>
internal sealed class NoInteractiveUser : ICurrentUser
{
    public bool IsAuthenticated => false;

    public Guid UserId => throw new InvalidOperationException("Worker não possui usuário interativo.");

    public string TimeZoneId => "America/Sao_Paulo";
}

internal sealed class NoPasswordVerifier : IPasswordVerifier
{
    public Task<bool> VerifyAsync(Guid userId, string password, CancellationToken ct) => Task.FromResult(false);
}
