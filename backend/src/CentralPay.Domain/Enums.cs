namespace CentralPay.Domain;

#pragma warning disable CA1008 // Enums persistidos como texto; não há valor "None" de negócio.

/// <summary>Estados persistidos da fatura (RN-06).</summary>
public enum InvoiceState
{
    RASCUNHO,
    PREVISTA,
    ABERTA,
    QUITADA_INFORMADA,
    QUITADA_CONFIRMADA,
    CANCELADA,
}

/// <summary>Situação derivada de vencimento (RN-07). Não é persistida.</summary>
public enum DueStatus
{
    SEM_VENCIMENTO,
    EM_DIA,
    VENCE_HOJE,
    ATRASADA,
    NAO_APLICAVEL,
}

public enum InvoiceSource
{
    MANUAL,
    IMPORTACAO,
    RECORRENCIA,
}

public enum AmountType
{
    FIXO,
    VARIAVEL,
}

public enum PaymentMethod
{
    PIX,
    BOLETO,
    TRANSFERENCIA,
    DEBITO_AUTOMATICO,
    CARTAO,
    DINHEIRO,
    OUTRO,
}

public enum PaymentRecordOrigin
{
    MANUAL,
    PROVIDER,
}

public enum PaymentRecordState
{
    ACTIVE,
    REVERSED,
}

public enum ActorType
{
    USUARIO,
    SISTEMA,
    WORKER,
}

public enum DocumentPurpose
{
    INVOICE,
    RECEIPT,
}

public enum DocumentScanState
{
    /// <summary>Assinatura de formato validada no upload; antimalware não configurado.</summary>
    ASSINATURA_VALIDADA,
}

public enum ImportSource
{
    UPLOAD_MANUAL,
    GMAIL,

    /// <summary>Boleto registrado consultado no DDA por parceiro autorizado (fase 3).</summary>
    DDA,

    /// <summary>Fatura consultada na API oficial do fornecedor (fase 3).</summary>
    API_FORNECEDOR,

    /// <summary>Fatura do cartão do próprio titular, lida pelo Open Finance via agregador (fase 3).</summary>
    OPEN_FINANCE,
}

public enum ImportStatus
{
    RECEBIDO,
    PROCESSANDO,
    REVISAO,
    CONCLUIDO,
    DUPLICADO,
    FALHA,
}

public enum NotificationKind
{
    VENCIMENTO_PROXIMO,
    VENCE_HOJE,
    ATRASO,
    REVISAO_PENDENTE,
    INTEGRACAO,
}

public enum JobStatus
{
    PENDENTE,
    EXECUTANDO,
    CONCLUIDO,
    FALHA,
}

public enum PrivacyRequestType
{
    EXPORT,
    DELETE,
}

public enum PrivacyRequestStatus
{
    SOLICITADA,
    PROCESSANDO,
    CONCLUIDA,
    FALHA,
}

#pragma warning restore CA1008
