using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Application.Invoices;

/// <summary>
/// Registro manual de quitação (RF-046..048). Nenhuma chamada a parceiro financeiro é feita (CT-14).
/// </summary>
public sealed class PaymentService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    public async Task<PaymentRecordDto> RegisterManualAsync(Guid invoiceId, ManualPaymentRequest request, CancellationToken ct)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Fatura não encontrada.");

        var errors = new ValidationCollector();
        decimal amount = 0;
        if (!Money.TryParse(request.Amount, out amount) || amount <= 0)
        {
            errors.Add("amount", "Informe o valor pago (ex.: 300.00).");
        }

        var today = TimeZones.Today(clock.UtcNow, user.TimeZoneId);
        if (request.PaidOn is null)
        {
            errors.Add("paidOn", "Informe a data do pagamento.");
        }
        else if (request.PaidOn.Value > today)
        {
            errors.Add("paidOn", "A data do pagamento não pode estar no futuro.");
        }
        else if (request.PaidOn.Value.Year < 2000)
        {
            errors.Add("paidOn", "Data inválida.");
        }

        if (!EnumParsing.TryParse<PaymentMethod>(request.Method, out var method))
        {
            errors.Add("method", "Selecione o método de pagamento.");
        }

        if (request.EvidenceDocumentId is { } docId)
        {
            var ok = await db.Documents.AnyAsync(
                d => d.Id == docId && d.OwnerUserId == user.UserId && d.DeletionAt == null && (d.InvoiceId == invoiceId || d.InvoiceId == null),
                ct);
            if (!ok)
            {
                errors.Add("evidenceDocumentId", "Comprovante não encontrado para esta fatura.");
            }
        }

        errors.ThrowIfAny();

        if (await db.PaymentRecords.AnyAsync(p => p.InvoiceId == invoiceId && p.State == PaymentRecordState.ACTIVE, ct))
        {
            throw new ConflictException("QUITACAO_DUPLICADA", "Esta fatura já possui um registro de quitação ativo.");
        }

        invoice.RegisterInformedPayment(amount);
        var record = new PaymentRecord(user.UserId, invoiceId, amount, request.PaidOn!.Value, method, request.EvidenceDocumentId, user.UserId);
        if (request.EvidenceDocumentId is { } evidenceId)
        {
            var doc = await db.Documents.FirstAsync(d => d.Id == evidenceId && d.OwnerUserId == user.UserId, ct);
            if (doc.InvoiceId is null)
            {
                doc.AttachToInvoice(invoiceId);
            }
        }

        db.PaymentRecords.Add(record);
        db.InvoiceEvents.Add(Audit.Event(
            invoice,
            user,
            EventTypes.PaymentInformed,
            clock.UtcNow,
            new { paymentId = record.Id, amount = Money.Format(amount), paidOn = record.PaidOn, method = method.ToString(), label = "Pagamento informado" }));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            throw new ConflictException("QUITACAO_DUPLICADA", "Esta fatura já possui um registro de quitação ativo.");
        }
        catch (ConcurrencyException)
        {
            throw new ConflictException("QUITACAO_DUPLICADA", "A fatura foi alterada por outra operação. Recarregue para ver a situação atual.");
        }

        return InvoiceService.MapPayment(record);
    }

    /// <summary>Corrige/estorna o registro declarado (RF-047). Não reverte transação bancária.</summary>
    public async Task<PaymentRecordDto> ReverseAsync(Guid invoiceId, Guid paymentId, ReversePaymentRequest request, CancellationToken ct)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Fatura não encontrada.");
        var record = await db.PaymentRecords.FirstOrDefaultAsync(p => p.Id == paymentId && p.InvoiceId == invoiceId && p.OwnerUserId == user.UserId, ct)
            ?? throw new NotFoundException("Registro de pagamento não encontrado.");

        record.Reverse(request.Reason, clock.UtcNow);
        invoice.RevertInformedPayment();
        db.InvoiceEvents.Add(Audit.Event(
            invoice,
            user,
            EventTypes.PaymentRecordReversed,
            clock.UtcNow,
            new { paymentId = record.Id, amount = Money.Format(record.Amount), paidOn = record.PaidOn, method = record.Method.ToString(), note = "Correção do registro; não reverte transação bancária." },
            record.ReversalReason));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (ConcurrencyException)
        {
            throw new ConflictException("CONFLITO_CONCORRENCIA", "A fatura foi alterada por outra operação. Recarregue e tente novamente.");
        }

        return InvoiceService.MapPayment(record);
    }
}
