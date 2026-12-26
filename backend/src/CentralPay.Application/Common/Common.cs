using System.Text.Json;
using CentralPay.Application.Abstractions;
using CentralPay.Domain;
using CentralPay.Domain.Entities;

namespace CentralPay.Application.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalItems, int TotalPages);

public static class Paging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize)
    {
        var p = page is null or < 1 ? 1 : page.Value;
        var s = pageSize is null or < 1 ? DefaultPageSize : Math.Min(pageSize.Value, MaxPageSize);
        return (p, s);
    }

    public static PagedResult<T> Create<T>(IReadOnlyList<T> items, int page, int pageSize, int total) =>
        new(items, page, pageSize, total, total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize));
}

public static class TimeZones
{
    public const string Default = "America/Sao_Paulo";

    public static bool IsValid(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
    }

    /// <summary>Data civil local do titular (RN-03).</summary>
    public static DateOnly Today(DateTimeOffset utcNow, string? timeZoneId)
    {
        var tz = TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId ?? Default, out var found)
            ? found
            : TimeZoneInfo.FindSystemTimeZoneById(Default);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, tz).DateTime);
    }
}

/// <summary>Escrita padronizada de eventos auditáveis (RF-070), com metadados redigidos.</summary>
public static class Audit
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static InvoiceEvent Event(
        Invoice invoice,
        ICurrentUser? user,
        string eventType,
        DateTimeOffset now,
        object? metadata = null,
        string? reason = null)
    {
        var actorType = user is { IsAuthenticated: true } ? ActorType.USUARIO : ActorType.SISTEMA;
        Guid? actorId = user is { IsAuthenticated: true } ? user.UserId : null;
        return new InvoiceEvent(
            invoice.OwnerUserId,
            invoice.Id,
            actorType,
            actorId,
            eventType,
            reason,
            JsonSerializer.Serialize(metadata ?? new { }, JsonOptions),
            now);
    }

    public static InvoiceEvent WorkerEvent(Invoice invoice, string eventType, DateTimeOffset now, object? metadata = null) =>
        new(invoice.OwnerUserId, invoice.Id, ActorType.WORKER, null, eventType, null, JsonSerializer.Serialize(metadata ?? new { }, JsonOptions), now);
}

public static class EventTypes
{
    public const string Created = "CRIADA";
    public const string Updated = "ATUALIZADA";
    public const string Confirmed = "CONFIRMADA";
    public const string Cancelled = "CANCELADA";
    public const string PaymentInformed = "PAGAMENTO_INFORMADO";
    public const string PaymentRecordReversed = "REGISTRO_PAGAMENTO_CORRIGIDO";
    public const string DocumentAttached = "DOCUMENTO_ANEXADO";
    public const string DocumentRemoved = "DOCUMENTO_REMOVIDO";
    public const string PaymentCodeCopied = "CODIGO_COPIADO";
    public const string ForecastGenerated = "PREVISAO_GERADA";
    public const string ImportLinked = "IMPORTACAO_ASSOCIADA";
    public const string DuplicateAcknowledged = "DUPLICIDADE_RECONHECIDA";
    public const string DuplicatedAsDraft = "DUPLICADA_COMO_RASCUNHO";
    public const string FieldsExtracted = "CAMPOS_EXTRAIDOS";
}

public static class Jobs
{
    public const string GenerateRecurrences = "recurrences.generate";
    public const string GenerateAlerts = "alerts.generate";
    public const string ProcessPrivacyRequest = "privacy.process";
    public const string Cleanup = "maintenance.cleanup";
    public const string ExtractImport = "import.extract";
    public const string SyncEmail = "email.sync";
    public const string ScheduleEmailSync = "email.schedule";
    public const string SyncProvider = "provider.sync";
}

public static class EnumParsing
{
    public static bool TryParse<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        return !string.IsNullOrWhiteSpace(value)
            && Enum.TryParse(value.Trim(), ignoreCase: true, out result)
            && Enum.IsDefined(result);
    }
}
