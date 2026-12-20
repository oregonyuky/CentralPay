using CentralPay.Domain.Common;

namespace CentralPay.Domain.Entities;

internal static class Text
{
    public static string Required(string? value, string field, int maxLength, string label)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("CAMPO_OBRIGATORIO", $"{label} é obrigatório.", field);
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException("CAMPO_MUITO_LONGO", $"{label} deve ter no máximo {maxLength} caracteres.", field);
        }

        return trimmed;
    }

    public static string? Optional(string? value, string field, int maxLength, string label)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException("CAMPO_MUITO_LONGO", $"{label} deve ter no máximo {maxLength} caracteres.", field);
        }

        return trimmed;
    }

    public static string Normalize(string value) => value.Trim().ToUpperInvariant();
}

/// <summary>Unidade de organização financeira (RF-008). Endereço é opcional.</summary>
public sealed class Residence : OwnedEntity
{
    private Residence()
    {
        Name = string.Empty;
    }

    public Residence(Guid ownerUserId, string? name, string? address) : base(ownerUserId)
    {
        Name = Text.Required(name, "name", 100, "Nome");
        Address = Text.Optional(address, "address", 300, "Endereço");
    }

    public string Name { get; private set; }

    public string? Address { get; private set; }

    public bool IsDefault { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public void Update(string? name, string? address)
    {
        Name = Text.Required(name, "name", 100, "Nome");
        Address = Text.Optional(address, "address", 300, "Endereço");
    }

    public void SetDefault(bool isDefault)
    {
        if (isDefault && IsArchived)
        {
            throw new DomainException("RESIDENCIA_ARQUIVADA", "Uma residência arquivada não pode ser a padrão.");
        }

        IsDefault = isDefault;
    }

    public void Archive(DateTimeOffset now)
    {
        if (IsArchived)
        {
            return;
        }

        ArchivedAt = now;
        IsDefault = false;
    }
}

/// <summary>Categoria de despesa (RF-009/010).</summary>
public sealed class Category : OwnedEntity
{
    public static readonly IReadOnlyList<string> InitialNames =
    [
        "Água", "Energia", "Aluguel", "Internet", "Condomínio", "Gás", "Telefonia", "Assinaturas", "Outros",
    ];

    private Category()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    public Category(Guid ownerUserId, string? name, string? color, string? icon) : base(ownerUserId)
    {
        Name = Text.Required(name, "name", 60, "Nome");
        NormalizedName = Text.Normalize(Name);
        Color = ValidateColor(color);
        Icon = Text.Optional(icon, "icon", 40, "Ícone");
    }

    public string Name { get; private set; }

    public string NormalizedName { get; private set; }

    public string? Color { get; private set; }

    public string? Icon { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public void Update(string? name, string? color, string? icon)
    {
        Name = Text.Required(name, "name", 60, "Nome");
        NormalizedName = Text.Normalize(Name);
        Color = ValidateColor(color);
        Icon = Text.Optional(icon, "icon", 40, "Ícone");
    }

    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;

    private static string? ValidateColor(string? color)
    {
        var value = Text.Optional(color, "color", 7, "Cor");
        if (value is null)
        {
            return null;
        }

        if (value.Length != 7 || value[0] != '#' || !value[1..].All(char.IsAsciiHexDigit))
        {
            throw new DomainException("COR_INVALIDA", "Informe a cor no formato #RRGGBB.", "color");
        }

        return value.ToUpperInvariant();
    }
}

/// <summary>Fornecedor/credor cadastrado pelo titular (RF-011/012).</summary>
public sealed class Supplier : OwnedEntity
{
    private Supplier()
    {
        Name = string.Empty;
    }

    public Supplier(Guid ownerUserId, string? name, Guid categoryId, string? customerReference, string? officialWebsite)
        : base(ownerUserId)
    {
        Name = Text.Required(name, "name", 120, "Nome");
        CategoryId = categoryId;
        CustomerReference = Text.Optional(customerReference, "customerReference", 80, "Identificação de cliente");
        OfficialWebsite = ValidateWebsite(officialWebsite);
    }

    public string Name { get; private set; }

    public Guid CategoryId { get; private set; }

    /// <summary>Identificação de cliente/unidade consumidora. Mascarada por padrão na UI (RNF-06).</summary>
    public string? CustomerReference { get; private set; }

    public string? OfficialWebsite { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public void Update(string? name, Guid categoryId, string? customerReference, string? officialWebsite)
    {
        Name = Text.Required(name, "name", 120, "Nome");
        CategoryId = categoryId;
        CustomerReference = Text.Optional(customerReference, "customerReference", 80, "Identificação de cliente");
        OfficialWebsite = ValidateWebsite(officialWebsite);
    }

    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;

    /// <summary>Somente HTTPS absoluto (13.1). O servidor nunca faz requisições a essa URL.</summary>
    public static string? ValidateWebsite(string? website)
    {
        var value = Text.Optional(website, "officialWebsite", 300, "Website oficial");
        if (value is null)
        {
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.Host.Contains('.', StringComparison.Ordinal))
        {
            throw new DomainException("WEBSITE_INVALIDO", "Informe um endereço HTTPS válido (ex.: https://www.exemplo.com.br).", "officialWebsite");
        }

        return uri.ToString();
    }
}
