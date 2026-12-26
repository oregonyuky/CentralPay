using System.Linq.Expressions;
using CentralPay.Application.Abstractions;
using CentralPay.Application.Common;
using CentralPay.Domain.Entities;
using CentralPay.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql;

namespace CentralPay.Infrastructure.Persistence;

public sealed class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>, IAppDbContext
{
    private readonly IClock _clock;
    private readonly IDataProtectionProvider _protection;
    private readonly IDataScope _scope;

    public AppDbContext(DbContextOptions<AppDbContext> options, IDataScope scope, IClock clock, IDataProtectionProvider protection)
        : base(options)
    {
        _clock = clock;
        _protection = protection;
        _scope = scope;
    }

    /// <summary>
    /// Usado pelos filtros globais (parametrizados por instância). Lido a cada consulta, e não no construtor:
    /// o contexto da requisição pode ser criado durante a autenticação do cookie (validador de security stamp),
    /// antes de <c>HttpContext.User</c> estar preenchido.
    /// </summary>
    public bool IsSystemScope => _scope.IsSystem;

    public Guid ScopeOwnerId => _scope.OwnerId;

    public DbSet<Residence> Residences => Set<Residence>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<RecurringRule> RecurringRules => Set<RecurringRule>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();

    public DbSet<InvoiceEvent> InvoiceEvents => Set<InvoiceEvent>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<Import> Imports => Set<Import>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<PrivacyRequest> PrivacyRequests => Set<PrivacyRequest>();

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<Integration> Integrations => Set<Integration>();

    public DbSet<IntegrationRule> IntegrationRules => Set<IntegrationRule>();

    public void ResetTracking() => ChangeTracker.Clear();

    public void ExpectRowVersion(Invoice invoice, uint rowVersion) =>
        Entry(invoice).Property(i => i.RowVersion).OriginalValue = rowVersion;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries<ITimestamped>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<Job>().Where(e => e.State == EntityState.Added))
        {
            entry.Entity.CreatedAt = now;
        }

        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException("O registro foi alterado por outra sessão. Recarregue e tente novamente.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new UniqueConstraintException("Violação de unicidade.", ex) { ConstraintName = pg.ConstraintName };
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pg)
        {
            throw new ForeignKeyException("Vínculo inválido.", ex) { ConstraintName = pg.ConstraintName };
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var protector = _protection.CreateProtector("CentralPay.PaymentData.v1");
        var protectedString = new ValueConverter<string?, string?>(
            v => v == null ? null : protector.Protect(v),
            v => v == null ? null : protector.Unprotect(v));

        // Tokens de e-mail têm propósito próprio: quem lê códigos de pagamento não lê tokens, e vice-versa.
        var tokenProtector = _protection.CreateProtector("CentralPay.IntegrationTokens.v1");
        var protectedToken = new ValueConverter<string?, string?>(
            v => v == null ? null : tokenProtector.Protect(v),
            v => v == null ? null : tokenProtector.Unprotect(v));

        builder.Entity<AppUser>(b =>
        {
            b.Property(u => u.Name).HasMaxLength(100).IsRequired();
            b.Property(u => u.TimeZoneId).HasMaxLength(64).IsRequired();
            b.Property(u => u.AccountStatus).HasMaxLength(32).IsRequired();
            b.Property(u => u.PolicyVersion).HasMaxLength(16).IsRequired();
        });

        builder.Entity<Residence>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Name).HasMaxLength(100);
            b.Property(x => x.Address).HasMaxLength(300);
            b.HasIndex(x => x.OwnerUserId).IsUnique().HasFilter("is_default AND archived_at IS NULL").HasDatabaseName("ux_residences_owner_default");
        });

        builder.Entity<Category>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Name).HasMaxLength(60);
            b.Property(x => x.NormalizedName).HasMaxLength(60);
            b.Property(x => x.Color).HasMaxLength(7);
            b.Property(x => x.Icon).HasMaxLength(40);
            b.HasIndex(x => new { x.OwnerUserId, x.NormalizedName }).IsUnique().HasFilter("archived_at IS NULL").HasDatabaseName("ux_categories_owner_name_active");
        });

        builder.Entity<Supplier>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.CustomerReference).HasMaxLength(80);
            b.Property(x => x.OfficialWebsite).HasMaxLength(300);
            OwnedReference<Supplier, Category>(b, x => new { x.CategoryId, x.OwnerUserId }, "fk_suppliers_category_same_owner");
            b.HasIndex(x => new { x.OwnerUserId, x.Name });
        });

        builder.Entity<RecurringRule>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Description).HasMaxLength(200);
            b.Property(x => x.AmountType).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.FixedAmount).HasPrecision(14, 2);
            OwnedReference<RecurringRule, Residence>(b, x => new { x.ResidenceId, x.OwnerUserId }, "fk_recurring_rules_residence_same_owner");
            OwnedReference<RecurringRule, Supplier>(b, x => new { x.SupplierId, x.OwnerUserId }, "fk_recurring_rules_supplier_same_owner");
            OwnedReference<RecurringRule, Category>(b, x => new { x.CategoryId, x.OwnerUserId }, "fk_recurring_rules_category_same_owner");
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_recurring_rules_due_day", "nominal_due_day BETWEEN 1 AND 31");
                t.HasCheckConstraint("ck_recurring_rules_fixed_amount", "fixed_amount IS NULL OR fixed_amount > 0");
                t.HasCheckConstraint("ck_recurring_rules_months", "EXTRACT(DAY FROM start_month) = 1 AND EXTRACT(DAY FROM next_generation_month) = 1 AND (end_month IS NULL OR EXTRACT(DAY FROM end_month) = 1)");
            });
        });

        builder.Entity<Invoice>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Description).HasMaxLength(200);
            b.Property(x => x.Amount).HasPrecision(14, 2);
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ExternalDocumentNumber).HasMaxLength(60);
            b.Property(x => x.PaymentLine).HasConversion(protectedString);
            b.Property(x => x.PixPayload).HasConversion(protectedString);
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.Property(x => x.CancellationReason).HasMaxLength(500);
            b.Property(x => x.RowVersion).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
            b.Ignore(x => x.IsEffective);
            b.Ignore(x => x.IsSettled);
            OwnedReference<Invoice, Residence>(b, x => new { x.ResidenceId, x.OwnerUserId }, "fk_invoices_residence_same_owner");
            OwnedReference<Invoice, Supplier>(b, x => new { x.SupplierId, x.OwnerUserId }, "fk_invoices_supplier_same_owner");
            OwnedReference<Invoice, Category>(b, x => new { x.CategoryId, x.OwnerUserId }, "fk_invoices_category_same_owner");
            OwnedReference<Invoice, RecurringRule>(b, x => new { x.RecurringRuleId, x.OwnerUserId }, "fk_invoices_rule_same_owner");
            b.HasIndex(x => new { x.OwnerUserId, x.Competence, x.State });
            b.HasIndex(x => new { x.OwnerUserId, x.DueDate });
            b.HasIndex(x => new { x.OwnerUserId, x.SupplierId });
            b.HasIndex(x => new { x.OwnerUserId, x.RecurringRuleId, x.Competence })
                .IsUnique()
                .HasFilter("recurring_rule_id IS NOT NULL")
                .HasDatabaseName("ux_invoices_owner_rule_competence");
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_invoices_amount_positive", "amount IS NULL OR amount > 0");
                t.HasCheckConstraint("ck_invoices_currency", "currency = 'BRL'");
                t.HasCheckConstraint("ck_invoices_competence_first_day", "competence IS NULL OR EXTRACT(DAY FROM competence) = 1");
                t.HasCheckConstraint(
                    "ck_invoices_effective_complete",
                    "state IN ('RASCUNHO','PREVISTA','CANCELADA') OR (amount IS NOT NULL AND due_date IS NOT NULL AND competence IS NOT NULL AND residence_id IS NOT NULL AND supplier_id IS NOT NULL AND category_id IS NOT NULL)");
            });
        });

        builder.Entity<PaymentRecord>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Amount).HasPrecision(14, 2);
            b.Property(x => x.Method).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.Origin).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ReversalReason).HasMaxLength(500);
            OwnedReference<PaymentRecord, Invoice>(b, x => new { x.InvoiceId, x.OwnerUserId }, "fk_payment_records_invoice_same_owner");
            OwnedReference<PaymentRecord, Document>(b, x => new { x.EvidenceDocumentId, x.OwnerUserId }, "fk_payment_records_evidence_same_owner");
            b.HasIndex(x => x.InvoiceId).IsUnique().HasFilter("state = 'ACTIVE'").HasDatabaseName("ux_payment_records_active_per_invoice");
            b.ToTable(t => t.HasCheckConstraint("ck_payment_records_amount_positive", "amount > 0"));
        });

        builder.Entity<InvoiceEvent>(b =>
        {
            b.HasKey(x => x.Id);
            OwnerFk(b);
            b.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.EventType).HasMaxLength(48);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.Property(x => x.Metadata).HasColumnType("jsonb");
            OwnedReference<InvoiceEvent, Invoice>(b, x => new { x.InvoiceId, x.OwnerUserId }, "fk_invoice_events_invoice_same_owner");
            b.HasIndex(x => new { x.InvoiceId, x.OccurredAt });
            b.HasQueryFilter(OwnerFilter<InvoiceEvent>());
        });

        builder.Entity<Document>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.OriginalName).HasMaxLength(160);
            b.Property(x => x.StorageKey).HasMaxLength(200);
            b.Property(x => x.MimeType).HasMaxLength(64);
            b.Property(x => x.Sha256).HasMaxLength(64);
            b.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ScanState).HasConversion<string>().HasMaxLength(32);
            b.Ignore(x => x.IsDeleted);
            OwnedReference<Document, Invoice>(b, x => new { x.InvoiceId, x.OwnerUserId }, "fk_documents_invoice_same_owner");
            OwnedReference<Document, Import>(b, x => new { x.ImportId, x.OwnerUserId }, "fk_documents_import_same_owner");
            b.HasIndex(x => new { x.OwnerUserId, x.Sha256, x.Purpose }).HasDatabaseName("ix_documents_owner_hash_purpose");
            b.HasIndex(x => x.StorageKey).IsUnique();
        });

        builder.Entity<Import>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Source).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.SourceScope).HasMaxLength(100);
            b.Property(x => x.Sha256).HasMaxLength(64);
            b.Property(x => x.ErrorCode).HasMaxLength(64);
            b.Property(x => x.ExternalMessageId).HasMaxLength(200);
            b.Property(x => x.ExternalAttachmentId).HasMaxLength(200);
            b.Property(x => x.ExternalSender).HasMaxLength(200);
            OwnedReference<Import, Integration>(b, x => new { x.IntegrationId, x.OwnerUserId }, "fk_imports_integration_same_owner");
            b.Property(x => x.ExtractedFields).HasColumnType("jsonb");
            OwnedReference<Import, Invoice>(b, x => new { x.InvoiceId, x.OwnerUserId }, "fk_imports_invoice_same_owner");
            b.HasIndex(x => new { x.OwnerUserId, x.SourceScope, x.ExternalMessageId, x.ExternalAttachmentId })
                .IsUnique()
                .HasFilter("external_message_id IS NOT NULL AND external_attachment_id IS NOT NULL")
                .HasDatabaseName("ux_imports_external_identity");
            b.HasIndex(x => new { x.OwnerUserId, x.Status });
        });

        builder.Entity<Integration>(b =>
        {
            ConfigureOwned(b);
            b.ToTable("integrations");
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.AccountReference).HasMaxLength(120);
            b.Property(x => x.RefreshToken).HasColumnName("encrypted_tokens").HasConversion(protectedToken).HasMaxLength(4000);
            b.Property(x => x.Scopes).HasMaxLength(500);
            b.Property(x => x.LastErrorCode).HasMaxLength(64);
            b.Property(x => x.PendingStateHash).HasMaxLength(64);
            b.Property(x => x.PendingVerifier).HasConversion(protectedToken).HasMaxLength(1000);
            b.Property(x => x.ProviderKey).HasMaxLength(60);

            // Uma conexão por titular e tipo; para provedores, uma por provedor (NULLS NOT DISTINCT cobre o Gmail).
            b.HasIndex(x => new { x.OwnerUserId, x.Type, x.ProviderKey }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_integrations_owner_type");
            b.HasIndex(x => x.PendingStateHash).IsUnique().HasFilter("pending_state_hash IS NOT NULL");
        });

        builder.Entity<IntegrationRule>(b =>
        {
            ConfigureOwned(b);
            b.ToTable("integration_rules");
            b.Property(x => x.SenderPattern).HasMaxLength(200);
            b.Property(x => x.SubjectTerms).HasMaxLength(120);
            b.Ignore(x => x.IsDomain);
            OwnedReference<IntegrationRule, Integration>(b, x => new { x.IntegrationId, x.OwnerUserId }, "fk_integration_rules_integration_same_owner", DeleteBehavior.Cascade);
            OwnedReference<IntegrationRule, Supplier>(b, x => new { x.SupplierId, x.OwnerUserId }, "fk_integration_rules_supplier_same_owner");
            b.HasIndex(x => new { x.IntegrationId, x.SenderPattern, x.SubjectTerms }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_integration_rules_sender");
        });

        builder.Entity<Notification>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.Title).HasMaxLength(120);
            b.Property(x => x.Message).HasMaxLength(400);
            b.Property(x => x.DedupeKey).HasMaxLength(120);
            OwnedReference<Notification, Invoice>(b, x => new { x.InvoiceId, x.OwnerUserId }, "fk_notifications_invoice_same_owner", DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.OwnerUserId, x.DedupeKey }).IsUnique().HasDatabaseName("ux_notifications_owner_dedupe");
            b.HasIndex(x => new { x.OwnerUserId, x.ReadAt });
        });

        builder.Entity<NotificationPreference>(b =>
        {
            b.HasKey(x => x.Id);
            OwnerFk(b);
            b.HasIndex(x => x.OwnerUserId).IsUnique();
            b.HasQueryFilter(OwnerFilter<NotificationPreference>());
        });

        builder.Entity<PrivacyRequest>(b =>
        {
            ConfigureOwned(b);
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ReasonCode).HasMaxLength(64);
            b.Property(x => x.ResultStorageKey).HasMaxLength(200);
        });

        builder.Entity<Job>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(64);
            b.Property(x => x.Payload).HasColumnType("jsonb");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.UniqueKey).HasMaxLength(200);
            b.Property(x => x.LastErrorCode).HasMaxLength(64);
            b.HasIndex(x => x.UniqueKey).IsUnique();
            b.HasIndex(x => new { x.Status, x.RunAt });
        });

        builder.Entity<IdempotencyRecord>(b =>
        {
            b.HasKey(x => x.Id);
            OwnerFk(b);
            b.Property(x => x.Key).HasMaxLength(100);
            b.Property(x => x.Scope).HasMaxLength(200);
            b.Property(x => x.RequestHash).HasMaxLength(64);
            b.HasIndex(x => new { x.OwnerUserId, x.Key }).IsUnique();
            b.HasQueryFilter(OwnerFilter<IdempotencyRecord>());
        });

        builder.Entity<AuthSession>(b =>
        {
            b.HasKey(x => x.Id);
            b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => x.ExpiresAt);
        });

        ApplySnakeCase(builder);
    }

    /// <summary>
    /// Convenção snake_case para tabelas, colunas, chaves, FKs e índices (PostgreSQL),
    /// preservando nomes definidos explicitamente.
    /// </summary>
    private static void ApplySnakeCase(ModelBuilder builder)
    {
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table is not null)
            {
                entity.SetTableName(SnakeCase(table));
            }

            var storeObject = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(storeObject);
                if (column is not null && column != "xmin")
                {
                    property.SetColumnName(SnakeCase(column));
                }
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(SnakeCase(key.GetName()!));
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                fk.SetConstraintName(SnakeCase(fk.GetConstraintName()!));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(SnakeCase(index.GetDatabaseName()!));
            }
        }
    }

    public static string SnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var sb = new System.Text.StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var prev = i > 0 ? name[i - 1] : '\0';
                var next = i + 1 < name.Length ? name[i + 1] : '\0';
                if (i > 0 && prev != '_' && (char.IsLower(prev) || char.IsDigit(prev) || (char.IsUpper(prev) && char.IsLower(next))))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private Expression<Func<T, bool>> OwnerFilter<T>()
        where T : class, IOwned => e => IsSystemScope || e.OwnerUserId == ScopeOwnerId;

    private void ConfigureOwned<T>(EntityTypeBuilder<T> b)
        where T : OwnedEntity
    {
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.OwnerUserId });
        OwnerFk(b);
        b.HasQueryFilter(OwnerFilter<T>());
    }

    private static void OwnerFk<T>(EntityTypeBuilder<T> b)
        where T : class, IOwned
    {
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.OwnerUserId);
    }

    /// <summary>
    /// FK composta (id, owner_user_id) que garante, no banco, que entidades relacionadas pertençam ao mesmo titular (10.1).
    /// Com MATCH SIMPLE, FKs nulas não são verificadas.
    /// </summary>
    private static void OwnedReference<TDependent, TPrincipal>(
        EntityTypeBuilder<TDependent> b,
        Expression<Func<TDependent, object?>> foreignKey,
        string name,
        DeleteBehavior onDelete = DeleteBehavior.NoAction)
        where TDependent : class
        where TPrincipal : OwnedEntity
    {
        b.HasOne<TPrincipal>()
            .WithMany()
            .HasForeignKey(foreignKey)
            .HasPrincipalKey(p => new { p.Id, p.OwnerUserId })
            .OnDelete(onDelete)
            .HasConstraintName(name);
    }
}
