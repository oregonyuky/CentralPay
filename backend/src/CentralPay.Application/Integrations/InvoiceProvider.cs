namespace CentralPay.Application.Integrations;

/// <summary>
/// DDA (boletos registrados no CPF, por banco ou parceiro autorizado), API oficial de um fornecedor ou dados
/// do próprio titular pelo Open Finance (contas e cartões, via agregador).
/// </summary>
public enum ProviderKind
{
    DDA,
    FORNECEDOR,
    OPEN_FINANCE,
}

/// <summary>O que o provedor declara saber fazer (ERS 9.4: "suportar capacidades declaradas"). Nada é presumido.</summary>
public enum ProviderCapability
{
    /// <summary>Lista boletos registrados (DDA). Não cobre contas de consumo com código de arrecadação.</summary>
    BOLETOS_REGISTRADOS,

    /// <summary>Lista faturas de consumo (água, energia, gás...) do próprio fornecedor.</summary>
    FATURAS_DE_CONSUMO,

    /// <summary>Devolve a linha digitável ou o código de arrecadação.</summary>
    CODIGO_DE_PAGAMENTO,

    /// <summary>Devolve o PDF da fatura.</summary>
    DOCUMENTO_PDF,

    /// <summary>Informa se a cobrança já foi paga ou cancelada.</summary>
    SITUACAO_DE_PAGAMENTO,

    /// <summary>Lista as faturas do cartão de crédito (vencimento e valor total).</summary>
    FATURAS_DE_CARTAO,

    /// <summary>Lista boletos já pagos no extrato, para avisar quando uma conta em aberto parece paga.</summary>
    PAGAMENTOS_REALIZADOS,
}

/// <param name="Key">Identificador estável, minúsculo (ex.: "simulado-dda").</param>
/// <param name="Coverage">O que o provedor cobre e o que não cobre, em linguagem simples (ERS 12.3: sem prometer cobertura universal).</param>
/// <param name="ConsentText">Texto mostrado antes de conectar; o titular precisa aceitar.</param>
/// <param name="IsSimulated">Dados fictícios (só em Development e nos testes automatizados).</param>
/// <param name="RevokesRemotely">
/// Desconectar revoga o acesso no próprio provedor. Falso quando quem revoga é o titular, no painel do provedor
/// (ex.: acesso pessoal do Pluggy Passport): a tela diz onde fazer isso.
/// </param>
public sealed record ProviderInfo(
    string Key,
    string Name,
    ProviderKind Kind,
    IReadOnlyList<ProviderCapability> Capabilities,
    string Coverage,
    string ConsentText,
    bool IsSimulated,
    bool RevokesRemotely = true);

/// <param name="Credential">Credencial de longa duração. Gravada criptografada; nunca sai da aplicação.</param>
/// <param name="AccountReference">Conta ou documento já mascarado, só para exibir.</param>
public sealed record ProviderGrant(string Credential, string? AccountReference);

public enum ProviderBillStatus
{
    ABERTO,
    PAGO,
    CANCELADO,
}

/// <summary>Fatura ou boleto normalizado. Dados do provedor são tratados como não confiáveis e validados antes de usar.</summary>
/// <param name="Id">Identidade estável no provedor (até 200 caracteres).</param>
/// <param name="Issuer">Nome do beneficiário ou fornecedor.</param>
/// <param name="Competence">Mês de referência "yyyy-MM", se o provedor informar.</param>
/// <param name="HasDocument">Há PDF para baixar com <see cref="IInvoiceProvider.GetDocumentAsync"/>.</param>
public sealed record ProviderBill(
    string Id,
    string Issuer,
    decimal Amount,
    DateOnly DueDate,
    DateOnly? IssueDate,
    string? Competence,
    string? DocumentNumber,
    string? PaymentLine,
    ProviderBillStatus Status,
    bool HasDocument);

/// <summary>Débito já feito no extrato com código de boleto ou de arrecadação. Só serve para comparar com contas em aberto.</summary>
/// <param name="Id">Identidade estável no provedor.</param>
/// <param name="Date">Dia do pagamento, quando o provedor informa.</param>
/// <param name="PaymentCode">Linha digitável ou código de barras, como o banco informou.</param>
public sealed record ProviderPayment(string Id, DateOnly? Date, decimal Amount, string? PaymentCode);

/// <summary>
/// Porta de provedor de faturas (ERS 9.4 IInvoiceProvider, fase 3). Só consulta: nenhum método paga, agenda ou
/// altera cobranças. Um parceiro real (banco com DDA, agregador de Open Finance, API de concessionária) entra como
/// nova implementação registrada, depois de contrato e homologação.
/// </summary>
public interface IInvoiceProvider
{
    ProviderInfo Info { get; }

    /// <summary>
    /// Conecta depois do consentimento dado no CentralPay. Provedores que exigem redirecionamento ao parceiro
    /// (OAuth, consentimento de Open Finance) acrescentam o passo de retorno quando forem contratados.
    /// </summary>
    Task<ProviderGrant> ConnectAsync(Guid ownerUserId, CancellationToken ct);

    /// <summary>Faturas com vencimento a partir de <paramref name="from"/>. Lança <see cref="ProviderAuthorizationException"/> se o acesso caiu.</summary>
    Task<IReadOnlyList<ProviderBill>> ListBillsAsync(string credential, DateOnly from, CancellationToken ct);

    /// <summary>PDF da fatura, quando o provedor declara <see cref="ProviderCapability.DOCUMENTO_PDF"/>; nulo se não houver.</summary>
    Task<byte[]?> GetDocumentAsync(string credential, string billId, CancellationToken ct);

    /// <summary>Revoga o acesso no provedor. Melhor esforço: falha não impede a desconexão local.</summary>
    Task RevokeAsync(string credential, CancellationToken ct);

    /// <summary>
    /// Pagamentos de boleto feitos a partir de <paramref name="from"/>, quando o provedor declara
    /// <see cref="ProviderCapability.PAGAMENTOS_REALIZADOS"/>. Nunca muda nada sozinho: só gera um aviso ao titular.
    /// </summary>
    Task<IReadOnlyList<ProviderPayment>> ListPaymentsAsync(string credential, DateOnly from, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProviderPayment>>([]);

    /// <summary>
    /// Se o provedor pode ser oferecido a este titular. Acessos pessoais (que leem só os dados de quem gerou a
    /// credencial) ficam restritos à conta configurada; os demais valem para todos.
    /// </summary>
    bool IsAvailableFor(string ownerEmail) => true;
}

/// <summary>Acesso revogado ou expirado no provedor: a conexão passa a REQUER_RECONEXAO.</summary>
public sealed class ProviderAuthorizationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Falha temporária do provedor: o job tenta de novo com backoff.</summary>
public sealed class ProviderUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class ProviderOptions
{
    public const string Section = "Providers";

    /// <summary>Liga o provedor simulado de DDA. Só é aceito em Development e nos testes.</summary>
    public bool EnableSimulated { get; set; }

    /// <summary>Quantos dias para trás (pelo vencimento) a primeira sincronização cobre.</summary>
    public int InitialDays { get; set; } = 60;

    public int SyncIntervalHours { get; set; } = 24;

    public int MaxBillsPerSync { get; set; } = 200;
}
