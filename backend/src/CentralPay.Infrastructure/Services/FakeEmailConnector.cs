using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using CentralPay.Application.Integrations;
using CentralPay.Domain.Payments;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CentralPay.Infrastructure.Services;

public sealed record FakeEmailAttachment(string Id, string FileName, string MimeType, byte[] Content);

public sealed record FakeEmailMessage(string Id, string From, string Subject, DateTimeOffset ReceivedAt, IReadOnlyList<FakeEmailAttachment> Attachments, bool DmarcFail = false);

/// <summary>
/// Conector falso para testes automatizados e para experimentar a tela em desenvolvimento sem conta no Google.
/// Recusado fora de Development (ver DependencyInjection). Não fala com a rede.
/// </summary>
public sealed partial class FakeEmailConnector : IEmailConnector
{
    public const string ValidCode = "codigo-fake";

    private readonly ConcurrentDictionary<string, FakeEmailMessage> _messages = new();
    private readonly ConcurrentQueue<string> _queries = new();
    private readonly ConcurrentQueue<string> _revoked = new();
    private int _issued;

    public FakeEmailConnector(bool seedDemoMailbox = false)
    {
        if (seedDemoMailbox)
        {
            SeedDemo();
        }
    }

    public bool IsConfigured => true;

    public bool IsFake => true;

    /// <summary>Quando verdadeiro, qualquer refresh token é tratado como revogado (simula invalid_grant).</summary>
    public bool RevokeAll { get; set; }

    /// <summary>Simula o Gmail fora do ar na busca (erro transitório, sujeito a nova tentativa).</summary>
    public bool FailSearch { get; set; }

    public IReadOnlyCollection<string> Queries => _queries.ToArray();

    public IReadOnlyCollection<string> RevokedTokens => _revoked.ToArray();

    public void Add(FakeEmailMessage message) => _messages[message.Id] = message;

    public void Clear()
    {
        _messages.Clear();
        _queries.Clear();
        _revoked.Clear();
        RevokeAll = false;
        FailSearch = false;
    }

    public Uri BuildAuthorizationUrl(string state, string codeChallenge) =>
        // Em vez da tela do Google, volta direto para o callback, como se o titular tivesse autorizado.
        new($"/api/v1/integrations/gmail/callback?code={ValidCode}&state={Uri.EscapeDataString(state)}", UriKind.Relative);

    public Task<EmailTokenGrant> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct)
    {
        if (code != ValidCode || string.IsNullOrEmpty(codeVerifier))
        {
            throw new EmailAuthorizationException("AUTORIZACAO_RECUSADA", "Código inválido.");
        }

        var n = Interlocked.Increment(ref _issued);
        return Task.FromResult(new EmailTokenGrant($"fake-refresh-{n}", $"fake-access-{n}", "openid email https://www.googleapis.com/auth/gmail.messages.readonly", "titular.teste@gmail.com"));
    }

    public Task<string> GetAccessTokenAsync(string refreshToken, CancellationToken ct)
    {
        if (RevokeAll || _revoked.Contains(refreshToken))
        {
            throw new EmailAuthorizationException("AUTORIZACAO_REVOGADA", "Token revogado.");
        }

        return Task.FromResult("fake-access");
    }

    public Task<IReadOnlyList<string>> SearchAsync(string accessToken, string query, int max, CancellationToken ct)
    {
        _queries.Enqueue(query);
        if (FailSearch)
        {
            throw new EmailProviderException("Gmail simulado indisponível.");
        }

        var after = AfterRegex().Match(query) is { Success: true } m
            ? DateTimeOffset.ParseExact(m.Groups[1].Value, "yyyy/MM/dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : DateTimeOffset.MinValue;
        IReadOnlyList<string> ids = _messages.Values
            .Where(x => x.ReceivedAt >= after)
            .OrderByDescending(x => x.ReceivedAt)
            .Take(max)
            .Select(x => x.Id)
            .ToList();
        return Task.FromResult(ids);
    }

    public Task<EmailMessage> GetMessageAsync(string accessToken, string messageId, CancellationToken ct)
    {
        var m = _messages.TryGetValue(messageId, out var found) ? found : throw new EmailProviderException("Mensagem não encontrada.");
        return Task.FromResult(new EmailMessage(
            m.Id,
            GmailConnector.ParseAddress(m.From),
            m.Subject,
            m.ReceivedAt,
            // Como no Gmail: o token de download é longo e muda a cada leitura; a identidade (a.Id) é estável.
            m.Attachments.Select(a => new EmailAttachment(a.Id, a.FileName, a.MimeType, a.Content.LongLength, $"{a.Id}#{Guid.NewGuid():N}{new string('t', 400)}")).ToList(),
            m.DmarcFail));
    }

    public Task<byte[]> GetAttachmentAsync(string accessToken, string messageId, string attachmentId, CancellationToken ct)
    {
        var m = _messages.TryGetValue(messageId, out var found) ? found : throw new EmailProviderException("Mensagem não encontrada.");
        var id = attachmentId.Split('#')[0];
        var a = m.Attachments.FirstOrDefault(x => x.Id == id) ?? throw new EmailProviderException("Anexo não encontrado.");
        return Task.FromResult(a.Content);
    }

    public Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        _revoked.Enqueue(refreshToken);
        return Task.CompletedTask;
    }

    /// <summary>PDF fictício de conta de água, com linha de arrecadação válida pelos dígitos verificadores.</summary>
    public static byte[] FictitiousUtilityBill(string paymentLine, string documentNumber, decimal amount, DateOnly due, string competence)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        string[] lines =
        [
            "COMPANHIA DE AGUA FICTICIA - CNPJ 11.222.333/0001-81",
            $"Mes de referencia: {competence}",
            $"No do documento: {documentNumber}",
            $"Vencimento: {due.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            $"TOTAL A PAGAR R$ {amount.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}",
            $"{paymentLine[..12]} {paymentLine[12..24]} {paymentLine[24..36]} {paymentLine[36..]}",
        ];
        var y = 780.0;
        foreach (var line in lines)
        {
            page.AddText(line, 11, new PdfPoint(40, y), font);
            y -= 20;
        }

        return builder.Build();
    }

    private void SeedDemo()
    {
        // Linha sintética de arrecadação (R$ 98,76, empresa 9999 fictícia); não corresponde a cobrança real.
        var line = SyntheticUtilityLine(98.76m);
        var pdf = FictitiousUtilityBill(line, "DEMO-0001", 98.76m, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), DateTime.UtcNow.ToString("MM/yyyy", CultureInfo.InvariantCulture));
        Add(new FakeEmailMessage(
            "demo-msg-1",
            "Água Fictícia <faturas@agua-ficticia.example>",
            "Sua fatura de água chegou",
            DateTimeOffset.UtcNow.AddDays(-1),
            [new FakeEmailAttachment("demo-att-1", "fatura-agua.pdf", "application/pdf", pdf)]));
        Add(new FakeEmailMessage(
            "demo-msg-2",
            "Promoções <ofertas@loja-ficticia.example>",
            "Ofertas da semana",
            DateTimeOffset.UtcNow.AddDays(-2),
            [new FakeEmailAttachment("demo-att-2", "catalogo.pdf", "application/pdf", FictitiousUtilityBill(line, "NAO-E-FATURA", 1m, DateOnly.FromDateTime(DateTime.UtcNow), "01/2026"))]));
    }

    /// <summary>Linha de arrecadação (48 dígitos, saneamento, módulo 11) com empresa fictícia 9999.</summary>
    public static string SyntheticUtilityLine(decimal amount)
    {
        var cents = ((long)(amount * 100)).ToString("D11", CultureInfo.InvariantCulture);
        const string head = "828";
        const string company = "99990000000000000000000000000";
        var dv = PaymentCodeValidator.UtilityMod11(head + cents + company);
        var barcode = head + dv.ToString(CultureInfo.InvariantCulture) + cents + company;
        var sb = new System.Text.StringBuilder(48);
        for (var i = 0; i < 4; i++)
        {
            var block = barcode.Substring(i * 11, 11);
            sb.Append(block).Append(PaymentCodeValidator.UtilityMod11(block));
        }

        return sb.ToString();
    }

    [GeneratedRegex(@"after:(\d{4}/\d{2}/\d{2})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AfterRegex();
}
