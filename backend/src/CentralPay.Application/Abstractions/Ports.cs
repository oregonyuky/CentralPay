using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CentralPay.Application.Abstractions;

/// <summary>Fonte de tempo injetável (9.4 IClock).</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Titular autenticado da requisição.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid UserId { get; }

    string TimeZoneId { get; }
}

public sealed record UserInfo(Guid Id, string Name, string Email, string TimeZoneId);

/// <summary>Leitura mínima de usuários para jobs e casos de uso.</summary>
public interface IUserDirectory
{
    Task<UserInfo?> FindAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<UserInfo>> ListActiveAsync(CancellationToken ct);
}

/// <summary>Armazenamento privado de documentos (9.4 IDocumentStorage).</summary>
public interface IDocumentStorage
{
    /// <summary>Salva o conteúdo e retorna uma chave opaca, sem dados do usuário.</summary>
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct);

    Task<Stream?> OpenAsync(string storageKey, CancellationToken ct);

    Task DeleteAsync(string storageKey, CancellationToken ct);
}

/// <summary>Envio de e-mails transacionais (recuperação de senha, verificação).</summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string textBody, CancellationToken ct);
}

/// <summary>Reautenticação para operações sensíveis (RF-006).</summary>
public interface IPasswordVerifier
{
    Task<bool> VerifyAsync(Guid userId, string password, CancellationToken ct);
}

/// <summary>Fila persistente de jobs (12.1).</summary>
public interface IJobQueue
{
    /// <summary>Enfileira de forma idempotente por <paramref name="uniqueKey"/>. Retorna false se já existia.</summary>
    Task<bool> EnqueueAsync(string type, object payload, string uniqueKey, DateTimeOffset? runAt, CancellationToken ct);

    /// <summary>Remove jobs ainda pendentes do tipo cujo campo <paramref name="payloadField"/> vale <paramref name="value"/>.</summary>
    Task<int> CancelPendingAsync(string type, string payloadField, string value, CancellationToken ct);
}

/// <summary>Remoção definitiva de conta e dados (RF-006).</summary>
public interface IAccountEraser
{
    Task EraseAsync(Guid userId, CancellationToken ct);
}

/// <summary>Porta de persistência usada pelos casos de uso.</summary>
public interface IAppDbContext
{
    DbSet<Residence> Residences { get; }

    DbSet<Category> Categories { get; }

    DbSet<Supplier> Suppliers { get; }

    DbSet<RecurringRule> RecurringRules { get; }

    DbSet<Invoice> Invoices { get; }

    DbSet<PaymentRecord> PaymentRecords { get; }

    DbSet<InvoiceEvent> InvoiceEvents { get; }

    DbSet<Document> Documents { get; }

    DbSet<Import> Imports { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<NotificationPreference> NotificationPreferences { get; }

    DbSet<PrivacyRequest> PrivacyRequests { get; }

    DbSet<Job> Jobs { get; }

    DbSet<IdempotencyRecord> IdempotencyRecords { get; }

    DbSet<Integration> Integrations { get; }

    DbSet<IntegrationRule> IntegrationRules { get; }

    DatabaseFacade Database { get; }

    /// <summary>
    /// Persiste alterações. Traduz violação de unicidade em <see cref="Common.UniqueConstraintException"/>
    /// e conflito de concorrência em <see cref="Common.ConcurrencyException"/>.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Descarta alterações pendentes (após falha de unicidade tratada).</summary>
    void ResetTracking();

    /// <summary>Define o token de concorrência esperado (RN-19) antes de salvar.</summary>
    void ExpectRowVersion(Invoice invoice, uint rowVersion);
}
