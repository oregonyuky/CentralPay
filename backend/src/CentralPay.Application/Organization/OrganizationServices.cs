using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;
using CentralPay.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace CentralPay.Application.Organization;

public sealed record ResidenceDto(Guid Id, string Name, string? Address, bool IsDefault, bool IsArchived, DateTimeOffset? ArchivedAt);

public sealed record ResidenceRequest(string? Name, string? Address, bool? IsDefault);

public sealed record CategoryDto(Guid Id, string Name, string? Color, string? Icon, bool IsArchived);

public sealed record CategoryRequest(string? Name, string? Color, string? Icon);

public sealed record SupplierDto(
    Guid Id,
    string Name,
    Guid CategoryId,
    string CategoryName,
    string? CustomerReferenceMasked,
    string? CustomerReference,
    string? OfficialWebsite,
    bool IsArchived);

public sealed record SupplierRequest(string? Name, Guid? CategoryId, string? CustomerReference, string? OfficialWebsite);

/// <summary>Verifica vínculos com recursos do mesmo titular (RN-01) e não arquivados para novos vínculos (RN-16).</summary>
public sealed class LinkGuard(IAppDbContext db, ICurrentUser user)
{
    public async Task EnsureAsync(Guid? residenceId, Guid? supplierId, Guid? categoryId, ValidationCollector errors, LinkContext? existing, CancellationToken ct)
    {
        if (residenceId is { } r)
        {
            var residence = await db.Residences.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r && x.OwnerUserId == user.UserId, ct);
            if (residence is null)
            {
                errors.Add("residenceId", "Residência não encontrada.");
            }
            else if (residence.IsArchived && existing?.ResidenceId != r)
            {
                errors.Add("residenceId", "Residência arquivada não aceita novos vínculos.");
            }
        }

        if (supplierId is { } s)
        {
            var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s && x.OwnerUserId == user.UserId, ct);
            if (supplier is null)
            {
                errors.Add("supplierId", "Fornecedor não encontrado.");
            }
            else if (supplier.IsArchived && existing?.SupplierId != s)
            {
                errors.Add("supplierId", "Fornecedor arquivado não aceita novos vínculos.");
            }
        }

        if (categoryId is { } c)
        {
            var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c && x.OwnerUserId == user.UserId, ct);
            if (category is null)
            {
                errors.Add("categoryId", "Categoria não encontrada.");
            }
            else if (category.IsArchived && existing?.CategoryId != c)
            {
                errors.Add("categoryId", "Categoria arquivada não aceita novos vínculos.");
            }
        }
    }
}

public sealed record LinkContext(Guid? ResidenceId, Guid? SupplierId, Guid? CategoryId);

public sealed class ResidenceService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    public async Task<IReadOnlyList<ResidenceDto>> ListAsync(bool includeArchived, CancellationToken ct)
    {
        var query = db.Residences.AsNoTracking().Where(r => r.OwnerUserId == user.UserId);
        if (!includeArchived)
        {
            query = query.Where(r => r.ArchivedAt == null);
        }

        var items = await query.OrderByDescending(r => r.IsDefault).ThenBy(r => r.Name).ToListAsync(ct);
        return items.Select(Map).ToList();
    }

    public async Task<ResidenceDto> GetAsync(Guid id, CancellationToken ct) => Map(await LoadAsync(id, ct));

    public async Task<ResidenceDto> CreateAsync(ResidenceRequest request, CancellationToken ct)
    {
        var residence = new Residence(user.UserId, request.Name, request.Address);
        var hasDefault = await db.Residences.AnyAsync(r => r.OwnerUserId == user.UserId && r.IsDefault && r.ArchivedAt == null, ct);
        if (request.IsDefault == true || !hasDefault)
        {
            await ClearDefaultAsync(ct);
            residence.SetDefault(true);
        }

        db.Residences.Add(residence);
        await db.SaveChangesAsync(ct);
        return Map(residence);
    }

    public async Task<ResidenceDto> UpdateAsync(Guid id, ResidenceRequest request, CancellationToken ct)
    {
        var residence = await LoadAsync(id, ct);
        residence.Update(request.Name, request.Address);
        if (request.IsDefault == true && !residence.IsDefault)
        {
            await ClearDefaultAsync(ct);
            residence.SetDefault(true);
        }

        await db.SaveChangesAsync(ct);
        return Map(residence);
    }

    public async Task<ResidenceDto> ArchiveAsync(Guid id, CancellationToken ct)
    {
        var residence = await LoadAsync(id, ct);
        var wasDefault = residence.IsDefault;
        residence.Archive(clock.UtcNow);
        if (wasDefault)
        {
            var next = await db.Residences
                .Where(r => r.OwnerUserId == user.UserId && r.ArchivedAt == null && r.Id != id)
                .OrderBy(r => r.CreatedAt)
                .FirstOrDefaultAsync(ct);
            await db.SaveChangesAsync(ct);
            if (next is not null)
            {
                next.SetDefault(true);
            }
        }

        await db.SaveChangesAsync(ct);
        return Map(residence);
    }

    private async Task ClearDefaultAsync(CancellationToken ct)
    {
        var defaults = await db.Residences.Where(r => r.OwnerUserId == user.UserId && r.IsDefault).ToListAsync(ct);
        foreach (var d in defaults)
        {
            d.SetDefault(false);
        }

        if (defaults.Count > 0)
        {
            // Persiste antes de definir a nova padrão por causa do índice único parcial.
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<Residence> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Residences.FirstOrDefaultAsync(r => r.Id == id && r.OwnerUserId == user.UserId, ct)
        ?? throw new NotFoundException("Residência não encontrada.");

    private static ResidenceDto Map(Residence r) => new(r.Id, r.Name, r.Address, r.IsDefault, r.IsArchived, r.ArchivedAt);
}

public sealed class CategoryService(IAppDbContext db, ICurrentUser user, IClock clock)
{
    public async Task<IReadOnlyList<CategoryDto>> ListAsync(bool includeArchived, CancellationToken ct)
    {
        var query = db.Categories.AsNoTracking().Where(c => c.OwnerUserId == user.UserId);
        if (!includeArchived)
        {
            query = query.Where(c => c.ArchivedAt == null);
        }

        var items = await query.OrderBy(c => c.Name).ToListAsync(ct);
        return items.Select(Map).ToList();
    }

    public async Task<CategoryDto> CreateAsync(CategoryRequest request, CancellationToken ct)
    {
        var category = new Category(user.UserId, request.Name, request.Color, request.Icon);
        await EnsureUniqueAsync(category.NormalizedName, null, ct);
        db.Categories.Add(category);
        await SaveUniqueAsync(ct);
        return Map(category);
    }

    public async Task<CategoryDto> UpdateAsync(Guid id, CategoryRequest request, CancellationToken ct)
    {
        var category = await LoadAsync(id, ct);
        category.Update(request.Name, request.Color, request.Icon);
        await EnsureUniqueAsync(category.NormalizedName, id, ct);
        await SaveUniqueAsync(ct);
        return Map(category);
    }

    /// <summary>Arquiva sem remover (RF-010, RN-16): registros históricos permanecem.</summary>
    public async Task<CategoryDto> ArchiveAsync(Guid id, CancellationToken ct)
    {
        var category = await LoadAsync(id, ct);
        category.Archive(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Map(category);
    }

    /// <summary>Cria as categorias iniciais (RF-009) para um novo titular.</summary>
    public static IEnumerable<Category> InitialFor(Guid ownerUserId) =>
        Category.InitialNames.Select(n => new Category(ownerUserId, n, null, null));

    private async Task EnsureUniqueAsync(string normalized, Guid? exceptId, CancellationToken ct)
    {
        var exists = await db.Categories.AnyAsync(
            c => c.OwnerUserId == user.UserId && c.ArchivedAt == null && c.NormalizedName == normalized && c.Id != exceptId,
            ct);
        if (exists)
        {
            throw new DomainException("CATEGORIA_DUPLICADA", "Já existe uma categoria ativa com esse nome.", "name");
        }
    }

    private async Task SaveUniqueAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            throw new DomainException("CATEGORIA_DUPLICADA", "Já existe uma categoria ativa com esse nome.", "name");
        }
    }

    private async Task<Category> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Categories.FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == user.UserId, ct)
        ?? throw new NotFoundException("Categoria não encontrada.");

    private static CategoryDto Map(Category c) => new(c.Id, c.Name, c.Color, c.Icon, c.IsArchived);
}

public sealed class SupplierService(IAppDbContext db, ICurrentUser user, IClock clock, LinkGuard links)
{
    public async Task<IReadOnlyList<SupplierDto>> ListAsync(string? search, bool includeArchived, CancellationToken ct)
    {
        var query = db.Suppliers.AsNoTracking().Where(s => s.OwnerUserId == user.UserId);
        if (!includeArchived)
        {
            query = query.Where(s => s.ArchivedAt == null);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s => s.Name.ToLower().Contains(term));
        }

        var rows = await query
            .Join(db.Categories, s => s.CategoryId, c => c.Id, (s, c) => new { s, CategoryName = c.Name })
            .OrderBy(x => x.s.Name)
            .Take(500)
            .ToListAsync(ct);
        return rows.Select(x => Map(x.s, x.CategoryName, revealReference: false)).ToList();
    }

    public async Task<SupplierDto> GetAsync(Guid id, CancellationToken ct)
    {
        var supplier = await LoadAsync(id, ct);
        var categoryName = await db.Categories.Where(c => c.Id == supplier.CategoryId).Select(c => c.Name).FirstAsync(ct);
        return Map(supplier, categoryName, revealReference: true);
    }

    public async Task<SupplierDto> CreateAsync(SupplierRequest request, CancellationToken ct)
    {
        var errors = new ValidationCollector();
        if (request.CategoryId is null)
        {
            errors.Add("categoryId", "Selecione a categoria padrão.");
        }

        await links.EnsureAsync(null, null, request.CategoryId, errors, null, ct);
        var supplier = errors.Capture("name", () => new Supplier(user.UserId, request.Name, request.CategoryId ?? Guid.Empty, request.CustomerReference, request.OfficialWebsite));
        errors.ThrowIfAny();

        db.Suppliers.Add(supplier!);
        await db.SaveChangesAsync(ct);
        return await GetAsync(supplier!.Id, ct);
    }

    public async Task<SupplierDto> UpdateAsync(Guid id, SupplierRequest request, CancellationToken ct)
    {
        var supplier = await LoadAsync(id, ct);
        var errors = new ValidationCollector();
        if (request.CategoryId is null)
        {
            errors.Add("categoryId", "Selecione a categoria padrão.");
        }

        await links.EnsureAsync(null, null, request.CategoryId, errors, new LinkContext(null, null, supplier.CategoryId), ct);
        errors.Capture<object?>("name", () =>
        {
            supplier.Update(request.Name, request.CategoryId ?? Guid.Empty, request.CustomerReference, request.OfficialWebsite);
            return null;
        });
        errors.ThrowIfAny();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Arquiva sem apagar faturas associadas (RF-012).</summary>
    public async Task<SupplierDto> ArchiveAsync(Guid id, CancellationToken ct)
    {
        var supplier = await LoadAsync(id, ct);
        supplier.Archive(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<Supplier> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id && s.OwnerUserId == user.UserId, ct)
        ?? throw new NotFoundException("Fornecedor não encontrado.");

    private static SupplierDto Map(Supplier s, string categoryName, bool revealReference) => new(
        s.Id,
        s.Name,
        s.CategoryId,
        categoryName,
        s.CustomerReference is null ? null : PaymentCodeValidator.Mask(s.CustomerReference),
        revealReference ? s.CustomerReference : null,
        s.OfficialWebsite,
        s.IsArchived);
}
