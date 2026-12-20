using CentralPay.Application;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CentralPay.Infrastructure.Jobs;

public sealed class WorkerOptions
{
    public const string Section = "Worker";

    public int PollIntervalSeconds { get; set; } = 15;

    public int LeaseMinutes { get; set; } = 5;
}

/// <summary>
/// Executa jobs persistentes com lease e SKIP LOCKED: várias instâncias não executam o mesmo job (12.1).
/// Jobs com lease expirado são recuperados. Usado pelo Worker e pelos testes (execução determinística).
/// </summary>
public sealed class JobRunner(IServiceScopeFactory scopes, ILogger<JobRunner> logger)
{
    /// <summary>Enfileira os jobs periódicos (idempotente por chave de período).</summary>
    public async Task ScheduleRecurringAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
        var now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
        var hour = now.ToString("yyyy-MM-ddTHH", System.Globalization.CultureInfo.InvariantCulture);
        var day = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await queue.EnqueueAsync(Application.Common.Jobs.GenerateRecurrences, new { }, $"recurrences:{hour}", now, ct);
        await queue.EnqueueAsync(Application.Common.Jobs.GenerateAlerts, new { }, $"alerts:{hour}", now, ct);
        await queue.EnqueueAsync(Application.Common.Jobs.Cleanup, new { }, $"cleanup:{day}", now, ct);
        await queue.EnqueueAsync(Application.Common.Jobs.ScheduleEmailSync, new { }, $"email-schedule:{hour}", now, ct);
    }

    /// <summary>Reivindica e executa o próximo job disponível. Retorna false se não houver.</summary>
    public async Task<bool> RunNextAsync(TimeSpan lease, CancellationToken ct)
    {
        Job? job;
        using (var claimScope = scopes.CreateScope())
        {
            var db = claimScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = claimScope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var candidates = await db.Jobs
                .FromSqlInterpolated(
                    $"""
                    SELECT * FROM jobs
                    WHERE (status = 'PENDENTE' AND run_at <= {now})
                       OR (status = 'EXECUTANDO' AND lease_until < {now})
                    ORDER BY run_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(ct);
            job = candidates.FirstOrDefault();
            if (job is null)
            {
                return false;
            }

            if (job.Status == JobStatus.EXECUTANDO && job.Attempts >= job.MaxAttempts)
            {
                job.FailAttempt("LEASE_EXPIRADO", now);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return true;
            }

            job.Claim(now, lease);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        string? error = null;
        try
        {
            using var execScope = scopes.CreateScope();
            var dispatcher = execScope.ServiceProvider.GetRequiredService<JobDispatcher>();
            await dispatcher.RunAsync(job, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Registra somente o tipo do erro: mensagens podem conter dados pessoais.
            error = ex.GetType().Name;
            logger.LogWarning("Job {JobId} ({JobType}) falhou na tentativa {Attempt}: {Error}", job.Id, job.Type, job.Attempts, error);
        }

        using (var doneScope = scopes.CreateScope())
        {
            var db = doneScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = doneScope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
            var stored = await db.Jobs.FirstAsync(j => j.Id == job.Id, ct);
            if (error is null)
            {
                stored.Succeed(now);
            }
            else
            {
                stored.FailAttempt(error.Length > 64 ? error[..64] : error, now);
            }

            await db.SaveChangesAsync(ct);
        }

        return true;
    }

    /// <summary>Executa jobs até esvaziar a fila disponível (útil em testes).</summary>
    public async Task<int> DrainAsync(TimeSpan lease, CancellationToken ct, int max = 100)
    {
        var count = 0;
        while (count < max && await RunNextAsync(lease, ct))
        {
            count++;
        }

        return count;
    }
}
