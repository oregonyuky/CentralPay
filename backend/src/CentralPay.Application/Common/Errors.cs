namespace CentralPay.Application.Common;

/// <summary>Recurso inexistente ou inacessível ao titular (404, sem revelar existência).</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException() : base("Recurso não encontrado.")
    {
    }

    public NotFoundException(string message) : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>Conflito de domínio ou idempotência (409).</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string code, string message, object? details = null) : base(message)
    {
        Code = code;
        Details = details;
    }

    public ConflictException() : this("CONFLITO", "Conflito.")
    {
    }

    public ConflictException(string message) : this("CONFLITO", message)
    {
    }

    public ConflictException(string message, Exception innerException) : base(message, innerException)
    {
        Code = "CONFLITO";
    }

    public string Code { get; }

    public object? Details { get; }
}

/// <summary>Operação proibida para o titular (403).</summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException() : base("Operação não permitida.")
    {
    }

    public ForbiddenException(string message) : base(message)
    {
    }

    public ForbiddenException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>Conflito de concorrência otimista (RN-19).</summary>
public sealed class ConcurrencyException : Exception
{
    public ConcurrencyException() : base("O registro foi alterado por outra sessão. Recarregue e tente novamente.")
    {
    }

    public ConcurrencyException(string message) : base(message)
    {
    }

    public ConcurrencyException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>Violação de restrição de unicidade no banco.</summary>
public sealed class UniqueConstraintException : Exception
{
    public UniqueConstraintException(string? constraintName, Exception inner)
        : base("Violação de unicidade.", inner)
    {
        ConstraintName = constraintName;
    }

    public UniqueConstraintException() : base("Violação de unicidade.")
    {
    }

    public UniqueConstraintException(string message) : base(message)
    {
    }

    public UniqueConstraintException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public string? ConstraintName { get; }
}

/// <summary>Violação de chave estrangeira (ex.: vínculo com recurso de outro titular).</summary>
public sealed class ForeignKeyException : Exception
{
    public ForeignKeyException(string? constraintName, Exception inner)
        : base("Vínculo inválido.", inner)
    {
        ConstraintName = constraintName;
    }

    public ForeignKeyException() : base("Vínculo inválido.")
    {
    }

    public ForeignKeyException(string message) : base(message)
    {
    }

    public ForeignKeyException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public string? ConstraintName { get; }
}
