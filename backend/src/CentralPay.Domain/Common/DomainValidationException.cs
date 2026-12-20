namespace CentralPay.Domain.Common;

/// <summary>Coleção de erros por campo (mapeada para 400 com fieldErrors).</summary>
public sealed class DomainValidationException : DomainException
{
    public DomainValidationException(IReadOnlyDictionary<string, string[]> errors, string message = "Há campos inválidos ou obrigatórios não preenchidos.")
        : base("VALIDACAO", message)
    {
        Errors = errors;
    }

    public DomainValidationException() : this(new Dictionary<string, string[]>())
    {
    }

    public DomainValidationException(string message) : this(new Dictionary<string, string[]>(), message)
    {
    }

    public DomainValidationException(string message, Exception innerException) : base(message, innerException)
    {
        Errors = new Dictionary<string, string[]>();
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

/// <summary>Acumulador de erros de validação.</summary>
public sealed class ValidationCollector
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool HasErrors => _errors.Count > 0;

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list))
        {
            list = [];
            _errors[field] = list;
        }

        list.Add(message);
    }

    /// <summary>Executa a ação e converte <see cref="DomainException"/> em erro de campo.</summary>
    public T? Capture<T>(string field, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DomainValidationException ex)
        {
            foreach (var (key, messages) in ex.Errors)
            {
                foreach (var m in messages)
                {
                    Add(key, m);
                }
            }

            return default;
        }
        catch (DomainException ex)
        {
            Add(ex.Field ?? field, ex.Message);
            return default;
        }
    }

    public void ThrowIfAny()
    {
        if (HasErrors)
        {
            throw new DomainValidationException(_errors.ToDictionary(k => k.Key, v => v.Value.ToArray(), StringComparer.Ordinal));
        }
    }
}
