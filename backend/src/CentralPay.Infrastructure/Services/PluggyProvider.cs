using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Integrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CentralPay.Infrastructure.Services;

/// <summary>
/// Acesso pessoal do Pluggy Passport (meu.pluggy.ai): o titular conecta os próprios bancos pelo Open Finance no
/// Passport e gera ali um Client ID/Secret que lê só os dados dele. Gratuito para uso pessoal; dados de outras
/// pessoas ou uso comercial exigem plano pago da Pluggy. Por isso fica restrito ao e-mail configurado.
/// </summary>
public sealed class PluggyOptions
{
    public const string Section = "Pluggy";

    public string BaseUrl { get; set; } = "https://api.pluggy.ai";

    /// <summary>Client ID do "Acesso via API" do Passport.</summary>
    public string? ClientId { get; set; }

    /// <summary>Client Secret (aparece uma única vez no Passport e expira em 180 dias). Só no .env ou user-secrets.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>itemId de cada conexão compartilhada, separados por vírgula (o acesso pessoal não lista os itens).</summary>
    public string? ItemIds { get; set; }

    /// <summary>E-mail da conta do CentralPay que pode usar este acesso (a dona dos dados).</summary>
    public string? OwnerEmail { get; set; }

    public int TimeoutSeconds { get; set; } = 30;

    public IReadOnlyList<string> ParsedItemIds() =>
        (ItemIds ?? string.Empty).Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(PluggyProvider.IsSafeId)
            .Distinct(StringComparer.Ordinal)
            .Take(20)
            .ToList();

    /// <summary>Configuração começada (há Client ID) mas incompleta: o que falta, para o log de partida.</summary>
    public IReadOnlyList<string> Missing()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(ClientId)) missing.Add("Pluggy:ClientId");
        if (string.IsNullOrWhiteSpace(ClientSecret)) missing.Add("Pluggy:ClientSecret");
        if (ParsedItemIds().Count == 0) missing.Add("Pluggy:ItemIds");
        if (string.IsNullOrWhiteSpace(OwnerEmail)) missing.Add("Pluggy:OwnerEmail");
        return missing;
    }

    public bool IsConfigured => Missing().Count == 0;
}

/// <summary>Linha de partida sobre o Pluggy: só nomes de chaves, nunca valores.</summary>
public static class PluggyStartup
{
    public static void Log(PluggyOptions options, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            return;
        }

        var missing = options.Missing();
        if (missing.Count > 0)
        {
            logger.LogWarning("Pluggy: configuração incompleta, o provedor fica indisponível. Faltam {Missing}.", string.Join(", ", missing));
        }
        else
        {
            logger.LogInformation("Pluggy: acesso pessoal configurado com {Count} conexão(ões), restrito a uma conta do CentralPay.", options.ParsedItemIds().Count);
        }
    }
}

/// <summary>
/// Provedor Open Finance pelo Pluggy (fase 3, ADR-0013): faturas dos cartões de crédito e boletos pagos no extrato.
/// Só leitura: usa GET /items, /accounts, /bills e /transactions. Respostas do Pluggy são dados não confiáveis e
/// nunca vão para logs; a apiKey vive só em memória (2 h no Pluggy, reusada por até 100 min).
/// </summary>
public sealed class PluggyProvider(IHttpClientFactory httpFactory, IOptions<PluggyOptions> options, IClock clock, ILogger<PluggyProvider> logger) : IInvoiceProvider
{
    public const string ProviderKey = "pluggy";
    public const string HttpClientName = "pluggy";
    private const string CredentialPrefix = "pluggy-items:";
    private const int MaxPages = 20;

    private readonly PluggyOptions _o = options.Value;
    private readonly SemaphoreSlim _authLock = new(1, 1);
    private string? _apiKey;
    private DateTimeOffset _apiKeyUntil;

    public ProviderInfo Info { get; } = new(
        ProviderKey,
        "Open Finance (Pluggy)",
        ProviderKind.OPEN_FINANCE,
        [ProviderCapability.FATURAS_DE_CARTAO, ProviderCapability.SITUACAO_DE_PAGAMENTO, ProviderCapability.PAGAMENTOS_REALIZADOS],
        "Faturas dos cartões de crédito e boletos já pagos nas contas que você compartilhou no Pluggy Passport (Open Finance). "
            + "Não traz boletos em aberto registrados no seu CPF (DDA), contas de consumo nem o PDF da fatura. "
            + "Os dados são os da última atualização feita pelo Pluggy.",
        "Autorizo o CentralPay a ler, pelo meu acesso pessoal do Pluggy Passport configurado nesta instalação, as faturas dos meus "
            + "cartões e os boletos pagos nas minhas contas, só para sugerir contas para revisão e avisar quando uma conta em aberto "
            + "parecer paga. O CentralPay não paga, não transfere e não altera nada.",
        IsSimulated: false,
        RevokesRemotely: false);

    public bool IsAvailableFor(string ownerEmail) =>
        _o.IsConfigured && string.Equals(ownerEmail.Trim(), _o.OwnerEmail!.Trim(), StringComparison.OrdinalIgnoreCase);

    public async Task<ProviderGrant> ConnectAsync(Guid ownerUserId, CancellationToken ct)
    {
        var items = _o.ParsedItemIds();
        if (!_o.IsConfigured)
        {
            throw new ProviderAuthorizationException("PLUGGY_NAO_CONFIGURADO", "O acesso do Pluggy não está completo no servidor (veja o README).");
        }

        var banks = new List<string>();
        foreach (var item in items)
        {
            using var doc = await GetAsync($"/items/{Uri.EscapeDataString(item)}", ct);
            EnsureItemUsable(doc.RootElement);
            if (Str(doc.RootElement, "connector", "name") is { Length: > 0 and <= 60 } bank)
            {
                banks.Add(bank);
            }
        }

        var reference = banks.Count == 0 ? "Pluggy Passport" : string.Join(", ", banks.Distinct(StringComparer.Ordinal).Take(5)) + " (Open Finance)";
        logger.LogInformation("Pluggy: {Count} conexão(ões) conferida(s).", items.Count);
        return new ProviderGrant(CredentialPrefix + string.Join(',', items), reference.Length > 120 ? reference[..120] : reference);
    }

    public async Task<IReadOnlyList<ProviderBill>> ListBillsAsync(string credential, DateOnly from, CancellationToken ct)
    {
        var bills = new List<ProviderBill>();
        foreach (var item in ItemsOf(credential))
        {
            using (var doc = await GetAsync($"/items/{Uri.EscapeDataString(item)}", ct))
            {
                EnsureItemUsable(doc.RootElement);
            }

            foreach (var account in await ListPagedAsync($"/accounts?itemId={Uri.EscapeDataString(item)}&type=CREDIT", ct))
            {
                if (Str(account, "subtype") != "CREDIT_CARD" || Str(account, "id") is not { } accountId || !IsSafeId(accountId))
                {
                    continue;
                }

                var card = CardName(account);
                foreach (var bill in await ListPagedAsync($"/bills?accountId={Uri.EscapeDataString(accountId)}", ct))
                {
                    if (ToBill(bill, card) is { } b && b.DueDate >= from)
                    {
                        bills.Add(b);
                    }
                }
            }
        }

        return bills;
    }

    public async Task<IReadOnlyList<ProviderPayment>> ListPaymentsAsync(string credential, DateOnly from, CancellationToken ct)
    {
        var payments = new List<ProviderPayment>();
        var since = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var item in ItemsOf(credential))
        {
            foreach (var account in await ListPagedAsync($"/accounts?itemId={Uri.EscapeDataString(item)}&type=BANK", ct))
            {
                if (Str(account, "id") is not { } accountId || !IsSafeId(accountId))
                {
                    continue;
                }

                foreach (var tx in await ListPagedAsync($"/transactions?accountId={Uri.EscapeDataString(accountId)}&from={since}&pageSize=500", ct))
                {
                    if (ToPayment(tx) is { } p)
                    {
                        payments.Add(p);
                    }
                }
            }
        }

        return payments;
    }

    /// <summary>O Open Finance não entrega o PDF da fatura do cartão.</summary>
    public Task<byte[]?> GetDocumentAsync(string credential, string billId, CancellationToken ct) => Task.FromResult<byte[]?>(null);

    /// <summary>
    /// No acesso pessoal, quem revoga é o titular, no Passport (Acesso via API) ou no app do banco. Aqui só se esquece a
    /// apiKey; a credencial guardada já é apagada pela desconexão. Apagar o item no Pluggy desfaria a conexão do titular.
    /// </summary>
    public Task RevokeAsync(string credential, CancellationToken ct)
    {
        _apiKey = null;
        return Task.CompletedTask;
    }

    internal static bool IsSafeId(string? id) =>
        id is { Length: > 0 and <= 80 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static IReadOnlyList<string> ItemsOf(string credential) =>
        credential.StartsWith(CredentialPrefix, StringComparison.Ordinal)
            ? credential[CredentialPrefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries).Where(IsSafeId).ToList()
            : throw new ProviderAuthorizationException("AUTORIZACAO_REVOGADA", "Credencial do Pluggy inválida. Conecte de novo.");

    private static void EnsureItemUsable(JsonElement item)
    {
        // LOGIN_ERROR: consentimento do Open Finance revogado ou expirado no banco; só o titular resolve.
        if (Str(item, "status") == "LOGIN_ERROR")
        {
            throw new ProviderAuthorizationException("AUTORIZACAO_REVOGADA", "O banco recusou ou encerrou a autorização no Open Finance. Reconecte no Pluggy Passport.");
        }
    }

    private static string CardName(JsonElement account)
    {
        var name = (Str(account, "marketingName") is { Length: > 0 } m ? m : Str(account, "name") ?? "Cartão").Trim();
        var digits = new string((Str(account, "number") ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        var suffix = digits.Length >= 4 ? $" final {digits[^4..]}" : string.Empty;
        var label = $"Fatura {name}{suffix}";
        return label.Length > 120 ? label[..120] : label;
    }

    private static ProviderBill? ToBill(JsonElement bill, string card)
    {
        if (Str(bill, "id") is not { } id || !IsSafeId(id) || Date(bill, "dueDate") is not { } due || Num(bill, "totalAmount") is not { } total)
        {
            return null;
        }

        if (Str(bill, "totalAmountCurrencyCode") is { } currency && currency != "BRL")
        {
            return null;
        }

        var paid = 0m;
        if (bill.TryGetProperty("payments", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in list.EnumerateArray())
            {
                paid += Num(p, "amount") is { } a && a > 0 ? a : 0;
            }
        }

        // Fatura zerada ou com crédito não tem o que pagar; paga por inteiro (com 1 centavo de folga) sai da revisão.
        var status = total <= 0 || paid >= total - 0.01m ? ProviderBillStatus.PAGO : ProviderBillStatus.ABERTO;
        var amount = Math.Round(total, 2, MidpointRounding.AwayFromZero);
        return new ProviderBill("cartao:" + id, card, amount, due, null, due.ToString("yyyy-MM", CultureInfo.InvariantCulture), null, null, status, HasDocument: false);
    }

    private static ProviderPayment? ToPayment(JsonElement tx)
    {
        if (Str(tx, "type") != "DEBIT" || Str(tx, "id") is not { } id || !IsSafeId(id) || Date(tx, "date") is not { } date || Num(tx, "amount") is not { } amount)
        {
            return null;
        }

        if (!tx.TryGetProperty("paymentData", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("boletoMetadata", out var boleto) || boleto.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var code = Str(boleto, "digitableLine") is { Length: > 0 } line ? line : Str(boleto, "barcode");
        return code is { Length: > 0 and <= 120 } ? new ProviderPayment(id, date, Math.Abs(amount), code) : null;
    }

    private async Task<List<JsonElement>> ListPagedAsync(string path, CancellationToken ct)
    {
        var all = new List<JsonElement>();
        for (var page = 1; page <= MaxPages; page++)
        {
            using var doc = await GetAsync($"{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}page={page}", ct);
            var root = doc.RootElement;
            if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            {
                throw new ProviderUnavailableException("Resposta do Pluggy fora do formato esperado.");
            }

            all.AddRange(results.EnumerateArray().Select(e => e.Clone()));
            var totalPages = Num(root, "totalPages") is { } t ? (int)Math.Min(t, MaxPages) : 1;
            if (page >= totalPages)
            {
                break;
            }
        }

        return all;
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var key = await ApiKeyAsync(ct);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUri, path.TrimStart('/')));
            request.Headers.Add("X-API-KEY", key);
            using var response = await SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                _apiKey = null; // apiKey vencida: pede outra uma vez
                continue;
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized)
            {
                throw new ProviderAuthorizationException("CREDENCIAL_INVALIDA", "O Pluggy recusou as chaves configuradas no servidor.");
            }

            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                throw new ProviderAuthorizationException("AUTORIZACAO_REVOGADA", "Uma conexão não está mais compartilhada no Pluggy Passport. Confira o Acesso via API e conecte de novo.");
            }

            await EnsureSuccessAsync(response, ct);
            return await ReadJsonAsync(response, ct);
        }
    }

    private async Task<string> ApiKeyAsync(CancellationToken ct)
    {
        if (_apiKey is { } cached && clock.UtcNow < _apiKeyUntil)
        {
            return cached;
        }

        await _authLock.WaitAsync(ct);
        try
        {
            if (_apiKey is { } again && clock.UtcNow < _apiKeyUntil)
            {
                return again;
            }

            if (string.IsNullOrWhiteSpace(_o.ClientId) || string.IsNullOrWhiteSpace(_o.ClientSecret))
            {
                throw new ProviderAuthorizationException("PLUGGY_NAO_CONFIGURADO", "O acesso do Pluggy não está completo no servidor (veja o README).");
            }

            var body = JsonSerializer.Serialize(new { clientId = _o.ClientId, clientSecret = _o.ClientSecret });
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri, "auth"))
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var response = await SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // Par errado, secret vencido (180 dias), aplicação desligada ou IP fora da lista do Pluggy.
                throw new ProviderAuthorizationException("CREDENCIAL_INVALIDA", "O Pluggy recusou as chaves configuradas no servidor. Gere um novo secret no Passport, atualize o .env e conecte de novo.");
            }

            await EnsureSuccessAsync(response, ct);
            using var doc = await ReadJsonAsync(response, ct);
            var key = Str(doc.RootElement, "apiKey");
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ProviderUnavailableException("O Pluggy não devolveu a apiKey.");
            }

            _apiKey = key;
            _apiKeyUntil = clock.UtcNow.AddMinutes(100);
            return key;
        }
        finally
        {
            _authLock.Release();
        }
    }

    private Uri BaseUri
    {
        get
        {
            var url = _o.BaseUrl.TrimEnd('/') + "/";
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                ? uri
                : throw new InvalidOperationException("Pluggy:BaseUrl precisa ser uma URL https.");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            var http = httpFactory.CreateClient(HttpClientName);
            http.Timeout = TimeSpan.FromSeconds(Math.Clamp(_o.TimeoutSeconds, 5, 120));
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ProviderUnavailableException("Pluggy fora do ar ou sem rede.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ProviderUnavailableException("O Pluggy não respondeu a tempo.", ex);
        }
    }

    private static Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        // 429 (limite por minuto), 5xx e o resto: temporário, o job tenta de novo com backoff. O corpo não é lido nem logado.
        return response.IsSuccessStatusCode
            ? Task.CompletedTask
            : throw new ProviderUnavailableException($"Pluggy respondeu {(int)response.StatusCode}.");
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength is > 20_000_000)
        {
            throw new ProviderUnavailableException("Resposta do Pluggy grande demais.");
        }

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 64 }, ct);
        }
        catch (JsonException ex)
        {
            throw new ProviderUnavailableException("Resposta do Pluggy fora do formato esperado.", ex);
        }
    }

    private static string? Str(JsonElement e, params string[] path)
    {
        foreach (var p in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e))
            {
                return null;
            }
        }

        return e.ValueKind == JsonValueKind.String ? e.GetString() : null;
    }

    private static decimal? Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) && Math.Abs(d) < 1_000_000_000m ? d : null;

    /// <summary>Datas do Pluggy vêm em ISO 8601 (meia-noite UTC para vencimentos): vale o dia do calendário informado.</summary>
    private static DateOnly? Date(JsonElement e, string name) =>
        Str(e, name) is { Length: >= 10 } s && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
