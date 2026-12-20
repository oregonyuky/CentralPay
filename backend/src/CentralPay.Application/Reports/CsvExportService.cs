using System.Globalization;
using System.Text;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Application.Invoices;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Application.Reports;

/// <summary>
/// Exportação CSV (RF-066). Formato documentado em docs/api.md:
/// UTF-8 com BOM, separador ';', datas ISO (AAAA-MM-DD), valores com vírgula decimal sem milhar (ex.: 1680,40).
/// Células de texto iniciadas por = + - @ TAB CR são prefixadas com apóstrofo para neutralizar fórmulas.
/// </summary>
public sealed class CsvExportService(IAppDbContext db, ICurrentUser user, IClock clock, InvoiceService invoices)
{
    public const int MaxRows = 10_000;

    private static readonly string[] Header =
    [
        "id", "fornecedor", "categoria", "residencia", "descricao", "competencia", "vencimento", "valor", "moeda",
        "situacao", "situacao_vencimento", "origem", "numero_documento", "pago_em", "metodo_pagamento", "registro_pagamento",
    ];

    public async Task<byte[]> ExportAsync(InvoiceQuery query, CancellationToken ct)
    {
        var filtered = invoices.Filter(query);
        var rows = await filtered
            .OrderBy(i => i.Competence).ThenBy(i => i.DueDate).ThenBy(i => i.Id)
            .Take(MaxRows)
            .ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var payments = await db.PaymentRecords.AsNoTracking()
            .Where(p => p.OwnerUserId == user.UserId && p.State == PaymentRecordState.ACTIVE && ids.Contains(p.InvoiceId))
            .ToDictionaryAsync(p => p.InvoiceId, ct);
        var residences = await db.Residences.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var suppliers = await db.Suppliers.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var categories = await db.Categories.AsNoTracking().Where(x => x.OwnerUserId == user.UserId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var today = TimeZones.Today(clock.UtcNow, user.TimeZoneId);

        var sb = new StringBuilder();
        sb.AppendJoin(';', Header).Append("\r\n");
        foreach (var i in rows)
        {
            payments.TryGetValue(i.Id, out var payment);
            var cells = new[]
            {
                i.Id.ToString(),
                Text(i.SupplierId is { } s ? suppliers.GetValueOrDefault(s) : null),
                Text(i.CategoryId is { } c ? categories.GetValueOrDefault(c) : null),
                Text(i.ResidenceId is { } r ? residences.GetValueOrDefault(r) : null),
                Text(i.Description),
                i.Competence is { } comp ? Competence.Format(comp) : string.Empty,
                Date(i.DueDate),
                Amount(i.Amount),
                i.Currency,
                i.State.ToString(),
                InvoiceService.DueStatusFor(i.State, i.DueDate, today).ToString(),
                i.Source.ToString(),
                Text(i.ExternalDocumentNumber),
                Date(payment?.PaidOn),
                payment?.Method.ToString() ?? string.Empty,
                payment is null ? string.Empty : "Pagamento informado",
            };
            sb.AppendJoin(';', cells).Append("\r\n");
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        return [.. preamble, .. body];
    }

    /// <summary>Escapa e neutraliza fórmulas em células de texto (CSV injection).</summary>
    public static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var v = value;
        if (v[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '|' or '%')
        {
            v = "'" + v;
        }

        var needsQuotes = v.IndexOfAny([';', '"', '\n', '\r', ',']) >= 0 || v != v.Trim();
        v = v.Replace("\"", "\"\"", StringComparison.Ordinal);
        return needsQuotes ? $"\"{v}\"" : v;
    }

    private static string Date(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Amount(decimal? a) => a?.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') ?? string.Empty;
}
