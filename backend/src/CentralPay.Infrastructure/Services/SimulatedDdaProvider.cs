using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Integrations;
using CentralPay.Domain.Payments;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CentralPay.Infrastructure.Services;

/// <summary>
/// DDA simulado (fase 3): boletos FICTÍCIOS (banco 999, beneficiários inexistentes) para desenvolver e testar o
/// fluxo sem contrato com banco ou parceiro. Só é registrado em Development e nos testes. Os boletos são gerados a
/// partir do relógio: mês anterior (pago), mês atual e próximo (em aberto), mais um cancelado.
/// </summary>
public sealed class SimulatedDdaProvider(IClock clock) : IInvoiceProvider
{
    public const string ProviderKey = "simulado-dda";
    private const string CredentialPrefix = "sim-dda:";

    private readonly ConcurrentDictionary<string, bool> _revoked = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<ProviderBill> _extra = new();

    private readonly ConcurrentQueue<ProviderPayment> _payments = new();

    /// <summary>Testes: restringe o provedor a um e-mail, como um acesso pessoal.</summary>
    public string? OnlyFor { get; set; }

    public bool IsAvailableFor(string ownerEmail) => OnlyFor is null || string.Equals(OnlyFor, ownerEmail, StringComparison.OrdinalIgnoreCase);

    /// <summary>Testes: inclui um pagamento de boleto no "extrato" das próximas consultas.</summary>
    public void AddPayment(ProviderPayment payment) => _payments.Enqueue(payment);

    public Task<IReadOnlyList<ProviderPayment>> ListPaymentsAsync(string credential, DateOnly from, CancellationToken ct)
    {
        EnsureValid(credential);
        return Task.FromResult<IReadOnlyList<ProviderPayment>>(_payments.Where(p => p.Date is null || p.Date >= from).ToList());
    }

    public ProviderInfo Info { get; } = new(
        ProviderKey,
        "DDA simulado",
        ProviderKind.DDA,
        [ProviderCapability.BOLETOS_REGISTRADOS, ProviderCapability.CODIGO_DE_PAGAMENTO, ProviderCapability.DOCUMENTO_PDF, ProviderCapability.SITUACAO_DE_PAGAMENTO, ProviderCapability.PAGAMENTOS_REALIZADOS],
        "Boletos bancários registrados no seu CPF, como aluguel, condomínio e mensalidades. Não inclui contas de consumo pagas com código de arrecadação (água, energia, gás): para essas, use o Gmail ou o envio de arquivo.",
        "Autorizo o CentralPay a consultar, somente para leitura, os boletos registrados no meu CPF neste provedor, para que entrem na fila de revisão. O CentralPay não paga, não agenda e não altera boletos. Posso desconectar a qualquer momento. Este provedor é simulado: os boletos são fictícios.",
        IsSimulated: true);

    /// <summary>Testes: enquanto ligado, as consultas falham como indisponibilidade do provedor.</summary>
    public bool FailList { get; set; }

    /// <summary>Testes: revoga do lado do provedor, como se o titular tivesse cancelado o acesso no banco.</summary>
    public void RevokeAllAccess()
    {
        foreach (var key in _issued.Keys)
        {
            _revoked[key] = true;
        }
    }

    /// <summary>Testes: inclui um boleto extra nas próximas consultas.</summary>
    public void AddBill(ProviderBill bill) => _extra.Enqueue(bill);

    public IReadOnlyCollection<string> RevokedCredentials => _revoked.Keys.ToList();

    private readonly ConcurrentDictionary<string, Guid> _issued = new(StringComparer.Ordinal);

    public Task<ProviderGrant> ConnectAsync(Guid ownerUserId, CancellationToken ct)
    {
        var credential = CredentialPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _issued[credential] = ownerUserId;
        return Task.FromResult(new ProviderGrant(credential, "CPF •••.•••.•••-00 (simulado)"));
    }

    public Task<IReadOnlyList<ProviderBill>> ListBillsAsync(string credential, DateOnly from, CancellationToken ct)
    {
        EnsureValid(credential);
        if (FailList)
        {
            throw new ProviderUnavailableException("Provedor simulado indisponível.");
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        var bills = new List<ProviderBill>();
        for (var offset = -1; offset <= 1; offset++)
        {
            var m = month.AddMonths(offset);
            var paid = offset < 0;
            bills.Add(Bill($"condominio-{m:yyyy-MM}", "Condomínio Residencial Fictício", 650.00m, m.AddDays(9), m, paid));
            bills.Add(Bill($"escola-{m:yyyy-MM}", "Escola Fictícia de Idiomas", 389.90m, m.AddDays(4), m, paid));
        }

        bills.Add(Bill($"cancelado-{month:yyyy-MM}", "Loja Fictícia", 120.00m, month.AddDays(19), month, paid: false) with { Status = ProviderBillStatus.CANCELADO });
        bills.AddRange(_extra);
        IReadOnlyList<ProviderBill> result = bills.Where(b => b.DueDate >= from).OrderBy(b => b.DueDate).ToList();
        return Task.FromResult(result);
    }

    public Task<byte[]?> GetDocumentAsync(string credential, string billId, CancellationToken ct)
    {
        EnsureValid(credential);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        var bill = Enumerable.Range(-1, 3)
            .SelectMany(o => new[]
            {
                Bill($"condominio-{month.AddMonths(o):yyyy-MM}", "Condomínio Residencial Fictício", 650.00m, month.AddMonths(o).AddDays(9), month.AddMonths(o), false),
                Bill($"escola-{month.AddMonths(o):yyyy-MM}", "Escola Fictícia de Idiomas", 389.90m, month.AddMonths(o).AddDays(4), month.AddMonths(o), false),
            })
            .Concat(_extra)
            .FirstOrDefault(b => b.Id == billId);
        return Task.FromResult(bill is { HasDocument: true } ? Pdf(bill) : null);
    }

    public Task RevokeAsync(string credential, CancellationToken ct)
    {
        _revoked[credential] = true;
        return Task.CompletedTask;
    }

    private void EnsureValid(string credential)
    {
        if (!credential.StartsWith(CredentialPrefix, StringComparison.Ordinal) || _revoked.ContainsKey(credential))
        {
            throw new ProviderAuthorizationException("AUTORIZACAO_REVOGADA", "O acesso ao provedor foi revogado.");
        }
    }

    /// <summary>Só o condomínio tem PDF: a escola mostra o caso do provedor que traz apenas os dados.</summary>
    private static ProviderBill Bill(string id, string issuer, decimal amount, DateOnly due, DateOnly competence, bool paid) => new(
        id,
        issuer,
        amount,
        due,
        competence.AddDays(-5),
        competence.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        "SIM-" + id.ToUpperInvariant(),
        FictitiousBankLine(amount, due),
        paid ? ProviderBillStatus.PAGO : ProviderBillStatus.ABERTO,
        HasDocument: id.StartsWith("condominio-", StringComparison.Ordinal));

    /// <summary>Linha digitável de boleto (47 dígitos) do banco fictício 999, com valor e fator de vencimento embutidos.</summary>
    public static string FictitiousBankLine(decimal amount, DateOnly due)
    {
        // Fator de vencimento FEBRABAN: dias desde 07/10/1997, reiniciando em 1000 depois de 9999 (a partir de 22/02/2025).
        var days = due.DayNumber - new DateOnly(1997, 10, 7).DayNumber;
        var factor = days > 9999 ? ((days - 10000) % 9000) + 1000 : days;
        var cents = ((long)(amount * 100)).ToString("D10", CultureInfo.InvariantCulture);
        var without = "999" + "9" + factor.ToString("D4", CultureInfo.InvariantCulture) + cents + "0000000000000000000000001";
        var dv = PaymentCodeValidator.BankMod11(without);
        var barcode = without[..4] + dv.ToString(CultureInfo.InvariantCulture) + without[4..];
        var f1 = barcode[..4] + barcode.Substring(19, 5);
        var f2 = barcode.Substring(24, 10);
        var f3 = barcode.Substring(34, 10);
        return f1 + PaymentCodeValidator.Mod10(f1) + f2 + PaymentCodeValidator.Mod10(f2) + f3 + PaymentCodeValidator.Mod10(f3) + barcode[4] + barcode.Substring(5, 14);
    }

    private static byte[] Pdf(ProviderBill bill)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        var line = bill.PaymentLine ?? string.Empty;
        string[] lines =
        [
            "BOLETO FICTICIO - BANCO 999 (SIMULADO, NAO PAGAR)",
            $"Beneficiario: {Ascii(bill.Issuer)}",
            $"Referencia: {bill.Competence}",
            $"No do documento: {bill.DocumentNumber}",
            $"Vencimento: {bill.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            $"Valor do documento R$ {bill.Amount.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}",
            line.Length == 47 ? $"{line[..5]}.{line[5..10]} {line[10..15]}.{line[15..21]} {line[21..26]}.{line[26..32]} {line[32]} {line[33..]}" : line,
        ];
        var y = 780.0;
        foreach (var text in lines)
        {
            page.AddText(text, 11, new PdfPoint(40, y), font);
            y -= 20;
        }

        return builder.Build();
    }

    private static string Ascii(string value) =>
        new(value.Normalize(System.Text.NormalizationForm.FormD).Where(c => c < 128).ToArray());
}
