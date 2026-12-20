namespace CentralPay.Domain.Common;

/// <summary>
/// Violação de regra de negócio. <see cref="Code"/> é estável (contrato da API);
/// <see cref="Exception.Message"/> é texto em pt-BR para o usuário.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message, string? field = null)
        : base(message)
    {
        Code = code;
        Field = field;
    }

    public DomainException() : this("ERRO_DOMINIO", "Regra de negócio violada.") { }

    public DomainException(string message) : this("ERRO_DOMINIO", message) { }

    public DomainException(string message, Exception innerException) : base(message, innerException)
    {
        Code = "ERRO_DOMINIO";
    }

    public string Code { get; }

    /// <summary>Campo relacionado, quando a violação se refere a um campo específico.</summary>
    public string? Field { get; }
}
