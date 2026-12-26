using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Integrations;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Identity;
using CentralPay.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Infrastructure.Services;

public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>Diretório privado para anexos (volume local no desenvolvimento). Nunca servido estaticamente.</summary>
    public string RootPath { get; set; } = "./data/documents";
}

/// <summary>
/// Armazenamento em disco local com chaves aleatórias (sem nomes do usuário). Em produção, substituir por
/// implementação compatível com S3 privado via a mesma interface (9.3).
/// </summary>
public sealed class LocalDocumentStorage(IOptions<StorageOptions> options) : IDocumentStorage
{
    private string Root
    {
        get
        {
            var root = Path.GetFullPath(options.Value.RootPath);
            Directory.CreateDirectory(root);
            return root;
        }
    }

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
    {
        var ext = extension.ToLowerInvariant() switch
        {
            ".pdf" or ".png" or ".jpg" or ".jpeg" or ".json" => extension.ToLowerInvariant(),
            _ => ".bin",
        };
        var key = $"{DateTime.UtcNow:yyyy/MM}/{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}{ext}";
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
        return key;
    }

    public Task<Stream?> OpenAsync(string storageKey, CancellationToken ct)
    {
        var path = Resolve(storageKey);
        Stream? stream = File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true) : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        var path = Resolve(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>Impede path traversal: a chave precisa resolver dentro da raiz.</summary>
    private string Resolve(string key)
    {
        var root = Root;
        var full = Path.GetFullPath(Path.Combine(root, key));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Chave de armazenamento inválida.");
        }

        return full;
    }
}

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>"File" (caixa local de desenvolvimento) ou "Smtp".</summary>
    public string Mode { get; set; } = "File";

    public string FileDirectory { get; set; } = "./data/dev-mailbox";

    public string SmtpHost { get; set; } = "localhost";

    public int SmtpPort { get; set; } = 1025;

    public bool SmtpEnableSsl { get; set; }

    public string? SmtpUser { get; set; }

    public string? SmtpPassword { get; set; }

    public string From { get; set; } = "CentralPay <nao-responda@centralpay.local>";

    /// <summary>URL pública do frontend, usada em links de e-mail.</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:3000";
}

/// <summary>Caixa de e-mail de desenvolvimento: grava mensagens em arquivos .eml (RF-004).</summary>
public sealed class FileEmailSender(IOptions<EmailOptions> options, ILogger<FileEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string textBody, CancellationToken ct)
    {
        var dir = Path.GetFullPath(options.Value.FileDirectory);
        Directory.CreateDirectory(dir);
        var name = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.eml";
        var content = new StringBuilder()
            .Append("From: ").Append(options.Value.From).Append("\r\n")
            .Append("To: ").Append(to).Append("\r\n")
            .Append("Subject: ").Append(subject).Append("\r\n")
            .Append("Content-Type: text/plain; charset=utf-8\r\n\r\n")
            .Append(textBody)
            .ToString();
        await File.WriteAllTextAsync(Path.Combine(dir, name), content, Encoding.UTF8, ct);

        // Nunca registra o conteúdo (pode conter tokens); apenas o fato do envio.
        logger.LogInformation("E-mail de desenvolvimento gravado em {File}.", name);
    }
}

/// <summary>Envio SMTP (ex.: Mailpit no Docker Compose, ou provedor em produção).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string textBody, CancellationToken ct)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.SmtpHost, o.SmtpPort) { EnableSsl = o.SmtpEnableSsl };
        if (!string.IsNullOrEmpty(o.SmtpUser))
        {
            client.Credentials = new NetworkCredential(o.SmtpUser, o.SmtpPassword);
        }

        using var message = new MailMessage(new MailAddress(ParseAddress(o.From).Address, ParseAddress(o.From).DisplayName), new MailAddress(to))
        {
            Subject = subject,
            Body = textBody,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        await client.SendMailAsync(message, ct);
    }

    private static MailAddress ParseAddress(string value) => new(value);
}

/// <summary>Fila de jobs persistida no PostgreSQL com chave única (idempotente).</summary>
public sealed class DbJobQueue(AppDbContext db, IClock clock) : IJobQueue
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<bool> EnqueueAsync(string type, object payload, string uniqueKey, DateTimeOffset? runAt, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO jobs (id, type, payload, status, run_at, attempts, max_attempts, unique_key, created_at)
            VALUES ({Guid.CreateVersion7()}, {type}, CAST({JsonSerializer.Serialize(payload, Json)} AS jsonb), 'PENDENTE', {runAt ?? now}, 0, 5, {uniqueKey}, {now})
            ON CONFLICT (unique_key) DO NOTHING
            """,
            ct);
        return rows > 0;
    }

    public Task<int> CancelPendingAsync(string type, string payloadField, string value, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM jobs WHERE status = 'PENDENTE' AND type = {type} AND payload ->> {payloadField} = {value}",
            ct);
}

/// <summary>Leitura de titulares ativos para jobs.</summary>
public sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public async Task<UserInfo?> FindAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserInfo(u.Id, u.Name, u.Email ?? string.Empty, u.TimeZoneId))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<UserInfo>> ListActiveAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.AccountStatus == AccountStatus.Active)
            .Select(u => new UserInfo(u.Id, u.Name, u.Email ?? string.Empty, u.TimeZoneId))
            .ToListAsync(ct);
}

/// <summary>
/// Exclusão definitiva (RF-006): remove arquivos e o usuário; o banco remove os dados privados em cascata
/// (FK owner_user_id ON DELETE CASCADE). Executado pelo worker em escopo de sistema.
/// </summary>
public sealed class AccountEraser(AppDbContext db, IDocumentStorage storage, IEmailConnector email, IEnumerable<IInvoiceProvider> providers, IJobQueue jobs, ILogger<AccountEraser> logger) : IAccountEraser
{
    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        var keys = await db.Documents.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).Select(d => d.StorageKey).ToListAsync(ct);
        var exportKeys = await db.PrivacyRequests.IgnoreQueryFilters().Where(p => p.OwnerUserId == userId && p.ResultStorageKey != null).Select(p => p.ResultStorageKey!).ToListAsync(ct);

        // Revoga no Google e nos provedores antes de apagar as credenciais (RF-042); falha externa não impede a exclusão.
        var integrations = await db.Integrations.IgnoreQueryFilters().Where(i => i.OwnerUserId == userId).ToListAsync(ct);
        foreach (var integration in integrations)
        {
            var jobType = integration.Type == IntegrationType.GMAIL ? Application.Common.Jobs.SyncEmail : Application.Common.Jobs.SyncProvider;
            await jobs.CancelPendingAsync(jobType, "integrationId", integration.Id.ToString(), ct);
            if (integration.RefreshToken is not { } token)
            {
                continue;
            }

            if (integration.Type == IntegrationType.GMAIL)
            {
                await email.RevokeAsync(token, ct);
            }
            else if (providers.FirstOrDefault(p => p.Info.Key == integration.ProviderKey) is { } provider)
            {
                await ProviderCalls.RevokeQuietlyAsync(provider, token, logger, ct);
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Quebra referências circulares opcionais antes da cascata.
        await db.PaymentRecords.IgnoreQueryFilters().Where(p => p.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Documents.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Imports.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.IntegrationRules.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Integrations.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Notifications.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.InvoiceEvents.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Invoices.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.RecurringRules.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Suppliers.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Categories.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Residences.IgnoreQueryFilters().Where(d => d.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);

        foreach (var key in keys.Concat(exportKeys))
        {
            await storage.DeleteAsync(key, ct);
        }

        logger.LogInformation("Conta e dados removidos ({Files} arquivos).", keys.Count + exportKeys.Count);
    }
}
