using CentralPay.Application.Abstractions;

namespace CentralPay.Infrastructure.Persistence;

/// <summary>
/// Escopo de dados aplicado como filtro global (defesa em profundidade, RNF-03).
/// Requisições HTTP enxergam somente o titular autenticado; o worker usa escopo de sistema explícito.
/// </summary>
public interface IDataScope
{
    bool IsSystem { get; }

    Guid OwnerId { get; }
}

/// <summary>Escopo de sistema, usado somente pelo worker, migrações e seeds.</summary>
public sealed class SystemDataScope : IDataScope
{
    public bool IsSystem => true;

    public Guid OwnerId => Guid.Empty;
}

/// <summary>Escopo derivado do usuário autenticado; anônimo não enxerga dados privados.</summary>
public sealed class UserDataScope(ICurrentUser user) : IDataScope
{
    public bool IsSystem => false;

    public Guid OwnerId => user.IsAuthenticated ? user.UserId : Guid.Empty;
}

/// <summary>Relógio de produção.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
