namespace CentralPay.Domain.Entities;

/// <summary>Recurso privado que pertence a um único titular (RN-01).</summary>
public interface IOwned
{
    Guid OwnerUserId { get; }
}

public interface ITimestamped
{
    DateTimeOffset CreatedAt { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

public abstract class OwnedEntity : IOwned, ITimestamped
{
    protected OwnedEntity()
    {
    }

    protected OwnedEntity(Guid ownerUserId)
    {
        if (ownerUserId == Guid.Empty)
        {
            throw new ArgumentException("Titular obrigatório.", nameof(ownerUserId));
        }

        OwnerUserId = ownerUserId;
    }

    public Guid Id { get; protected set; } = Guid.CreateVersion7();

    public Guid OwnerUserId { get; protected set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
