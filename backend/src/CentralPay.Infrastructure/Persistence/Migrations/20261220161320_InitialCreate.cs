using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CentralPay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asp_net_roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    policy_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    policy_version = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    security_stamp = table.Column<string>(type: "text", nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                    phone_number = table.Column<string>(type: "text", nullable: true),
                    phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    access_failed_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    unique_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jobs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_role_claims",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_role_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_asp_net_role_claims_asp_net_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "asp_net_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_user_claims",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_user_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_asp_net_user_claims_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_user_logins",
                columns: table => new
                {
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    provider_key = table.Column<string>(type: "text", nullable: false),
                    provider_display_name = table.Column<string>(type: "text", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_user_logins", x => new { x.login_provider, x.provider_key });
                    table.ForeignKey(
                        name: "fk_asp_net_user_logins_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_user_roles",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_user_roles", x => new { x.user_id, x.role_id });
                    table.ForeignKey(
                        name: "fk_asp_net_user_roles_asp_net_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "asp_net_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_asp_net_user_roles_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "asp_net_user_tokens",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asp_net_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                    table.ForeignKey(
                        name: "fk_asp_net_user_tokens_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "auth_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket = table.Column<byte[]>(type: "bytea", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auth_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_auth_sessions_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    icon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                    table.UniqueConstraint("ak_categories_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_categories_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    scope = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response_status = table.Column<int>(type: "integer", nullable: true),
                    response_body = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_idempotency_records_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_preferences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    days_before = table.Column<int[]>(type: "integer[]", nullable: false),
                    in_app_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_preferences", x => x.id);
                    table.ForeignKey(
                        name: "fk_notification_preferences_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "privacy_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    result_storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    result_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_privacy_requests", x => x.id);
                    table.UniqueConstraint("ak_privacy_requests_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_privacy_requests_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "residences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_residences", x => x.id);
                    table.UniqueConstraint("ak_residences_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_residences_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    official_website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                    table.UniqueConstraint("ak_suppliers_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_suppliers_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_suppliers_category_same_owner",
                        columns: x => new { x.category_id, x.owner_user_id },
                        principalTable: "categories",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "recurring_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    residence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nominal_due_day = table.Column<int>(type: "integer", nullable: false),
                    amount_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    fixed_amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    start_month = table.Column<DateOnly>(type: "date", nullable: false),
                    end_month = table.Column<DateOnly>(type: "date", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    next_generation_month = table.Column<DateOnly>(type: "date", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recurring_rules", x => x.id);
                    table.UniqueConstraint("ak_recurring_rules_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.CheckConstraint("ck_recurring_rules_due_day", "nominal_due_day BETWEEN 1 AND 31");
                    table.CheckConstraint("ck_recurring_rules_fixed_amount", "fixed_amount IS NULL OR fixed_amount > 0");
                    table.CheckConstraint("ck_recurring_rules_months", "EXTRACT(DAY FROM start_month) = 1 AND EXTRACT(DAY FROM next_generation_month) = 1 AND (end_month IS NULL OR EXTRACT(DAY FROM end_month) = 1)");
                    table.ForeignKey(
                        name: "fk_recurring_rules_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_recurring_rules_category_same_owner",
                        columns: x => new { x.category_id, x.owner_user_id },
                        principalTable: "categories",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_recurring_rules_residence_same_owner",
                        columns: x => new { x.residence_id, x.owner_user_id },
                        principalTable: "residences",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_recurring_rules_supplier_same_owner",
                        columns: x => new { x.supplier_id, x.owner_user_id },
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    residence_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recurring_rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    competence = table.Column<DateOnly>(type: "date", nullable: true),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    state = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_document_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    payment_line = table.Column<string>(type: "text", nullable: true),
                    pix_payload = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoices", x => x.id);
                    table.UniqueConstraint("ak_invoices_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.CheckConstraint("ck_invoices_amount_positive", "amount IS NULL OR amount > 0");
                    table.CheckConstraint("ck_invoices_competence_first_day", "competence IS NULL OR EXTRACT(DAY FROM competence) = 1");
                    table.CheckConstraint("ck_invoices_currency", "currency = 'BRL'");
                    table.CheckConstraint("ck_invoices_effective_complete", "state IN ('RASCUNHO','PREVISTA','CANCELADA') OR (amount IS NOT NULL AND due_date IS NOT NULL AND competence IS NOT NULL AND residence_id IS NOT NULL AND supplier_id IS NOT NULL AND category_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_invoices_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_invoices_category_same_owner",
                        columns: x => new { x.category_id, x.owner_user_id },
                        principalTable: "categories",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_invoices_residence_same_owner",
                        columns: x => new { x.residence_id, x.owner_user_id },
                        principalTable: "residences",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_invoices_rule_same_owner",
                        columns: x => new { x.recurring_rule_id, x.owner_user_id },
                        principalTable: "recurring_rules",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_invoices_supplier_same_owner",
                        columns: x => new { x.supplier_id, x.owner_user_id },
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "imports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_message_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    external_attachment_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    source_scope = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    extracted_fields = table.Column<string>(type: "jsonb", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_imports", x => x.id);
                    table.UniqueConstraint("ak_imports_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_imports_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_imports_invoice_same_owner",
                        columns: x => new { x.invoice_id, x.owner_user_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "invoice_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    event_type = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    metadata = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_events_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_invoice_events_invoice_same_owner",
                        columns: x => new { x.invoice_id, x.owner_user_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    message = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    scheduled_for = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dedupe_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.UniqueConstraint("ak_notifications_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_notifications_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_invoice_same_owner",
                        columns: x => new { x.invoice_id, x.owner_user_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "id", "owner_user_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    import_id = table.Column<Guid>(type: "uuid", nullable: true),
                    original_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mime_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scan_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    deletion_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_documents", x => x.id);
                    table.UniqueConstraint("ak_documents_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_documents_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_documents_import_same_owner",
                        columns: x => new { x.import_id, x.owner_user_id },
                        principalTable: "imports",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_documents_invoice_same_owner",
                        columns: x => new { x.invoice_id, x.owner_user_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateTable(
                name: "payment_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                    method = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    evidence_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    declared_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reversed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reversal_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_records", x => x.id);
                    table.UniqueConstraint("ak_payment_records_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.CheckConstraint("ck_payment_records_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_payment_records_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_payment_records_evidence_same_owner",
                        columns: x => new { x.evidence_document_id, x.owner_user_id },
                        principalTable: "documents",
                        principalColumns: new[] { "id", "owner_user_id" });
                    table.ForeignKey(
                        name: "fk_payment_records_invoice_same_owner",
                        columns: x => new { x.invoice_id, x.owner_user_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_role_claims_role_id",
                table: "asp_net_role_claims",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "role_name_index",
                table: "asp_net_roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_user_claims_user_id",
                table: "asp_net_user_claims",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_user_logins_user_id",
                table: "asp_net_user_logins",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_user_roles_role_id",
                table: "asp_net_user_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "email_index",
                table: "asp_net_users",
                column: "normalized_email");

            migrationBuilder.CreateIndex(
                name: "user_name_index",
                table: "asp_net_users",
                column: "normalized_user_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_auth_sessions_expires_at",
                table: "auth_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_auth_sessions_user_id",
                table: "auth_sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_categories_owner_user_id",
                table: "categories",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_categories_owner_name_active",
                table: "categories",
                columns: new[] { "owner_user_id", "normalized_name" },
                unique: true,
                filter: "archived_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_documents_import_id_owner_user_id",
                table: "documents",
                columns: new[] { "import_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_documents_invoice_id_owner_user_id",
                table: "documents",
                columns: new[] { "invoice_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_documents_owner_hash_purpose",
                table: "documents",
                columns: new[] { "owner_user_id", "sha256", "purpose" });

            migrationBuilder.CreateIndex(
                name: "ix_documents_owner_user_id",
                table: "documents",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_documents_storage_key",
                table: "documents",
                column: "storage_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_records_owner_user_id",
                table: "idempotency_records",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_records_owner_user_id_key",
                table: "idempotency_records",
                columns: new[] { "owner_user_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_imports_invoice_id_owner_user_id",
                table: "imports",
                columns: new[] { "invoice_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_imports_owner_user_id",
                table: "imports",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_imports_owner_user_id_status",
                table: "imports",
                columns: new[] { "owner_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_imports_external_identity",
                table: "imports",
                columns: new[] { "owner_user_id", "source_scope", "external_message_id", "external_attachment_id" },
                unique: true,
                filter: "external_message_id IS NOT NULL AND external_attachment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_events_invoice_id_occurred_at",
                table: "invoice_events",
                columns: new[] { "invoice_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_events_invoice_id_owner_user_id",
                table: "invoice_events",
                columns: new[] { "invoice_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_events_owner_user_id",
                table: "invoice_events",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_category_id_owner_user_id",
                table: "invoices",
                columns: new[] { "category_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_owner_user_id",
                table: "invoices",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_owner_user_id_competence_state",
                table: "invoices",
                columns: new[] { "owner_user_id", "competence", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_owner_user_id_due_date",
                table: "invoices",
                columns: new[] { "owner_user_id", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_owner_user_id_supplier_id",
                table: "invoices",
                columns: new[] { "owner_user_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_recurring_rule_id_owner_user_id",
                table: "invoices",
                columns: new[] { "recurring_rule_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_residence_id_owner_user_id",
                table: "invoices",
                columns: new[] { "residence_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_supplier_id_owner_user_id",
                table: "invoices",
                columns: new[] { "supplier_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_invoices_owner_rule_competence",
                table: "invoices",
                columns: new[] { "owner_user_id", "recurring_rule_id", "competence" },
                unique: true,
                filter: "recurring_rule_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_jobs_status_run_at",
                table: "jobs",
                columns: new[] { "status", "run_at" });

            migrationBuilder.CreateIndex(
                name: "ix_jobs_unique_key",
                table: "jobs",
                column: "unique_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_preferences_owner_user_id",
                table: "notification_preferences",
                column: "owner_user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notifications_invoice_id_owner_user_id",
                table: "notifications",
                columns: new[] { "invoice_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_owner_user_id",
                table: "notifications",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_owner_user_id_read_at",
                table: "notifications",
                columns: new[] { "owner_user_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "ux_notifications_owner_dedupe",
                table: "notifications",
                columns: new[] { "owner_user_id", "dedupe_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_records_evidence_document_id_owner_user_id",
                table: "payment_records",
                columns: new[] { "evidence_document_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_records_invoice_id_owner_user_id",
                table: "payment_records",
                columns: new[] { "invoice_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_records_owner_user_id",
                table: "payment_records",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_payment_records_active_per_invoice",
                table: "payment_records",
                column: "invoice_id",
                unique: true,
                filter: "state = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "ix_privacy_requests_owner_user_id",
                table: "privacy_requests",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_recurring_rules_category_id_owner_user_id",
                table: "recurring_rules",
                columns: new[] { "category_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_recurring_rules_owner_user_id",
                table: "recurring_rules",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_recurring_rules_residence_id_owner_user_id",
                table: "recurring_rules",
                columns: new[] { "residence_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_recurring_rules_supplier_id_owner_user_id",
                table: "recurring_rules",
                columns: new[] { "supplier_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_residences_owner_default",
                table: "residences",
                column: "owner_user_id",
                unique: true,
                filter: "is_default AND archived_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_category_id_owner_user_id",
                table: "suppliers",
                columns: new[] { "category_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_owner_user_id",
                table: "suppliers",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_owner_user_id_name",
                table: "suppliers",
                columns: new[] { "owner_user_id", "name" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asp_net_role_claims");

            migrationBuilder.DropTable(
                name: "asp_net_user_claims");

            migrationBuilder.DropTable(
                name: "asp_net_user_logins");

            migrationBuilder.DropTable(
                name: "asp_net_user_roles");

            migrationBuilder.DropTable(
                name: "asp_net_user_tokens");

            migrationBuilder.DropTable(
                name: "auth_sessions");

            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropTable(
                name: "invoice_events");

            migrationBuilder.DropTable(
                name: "jobs");

            migrationBuilder.DropTable(
                name: "notification_preferences");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "payment_records");

            migrationBuilder.DropTable(
                name: "privacy_requests");

            migrationBuilder.DropTable(
                name: "asp_net_roles");

            migrationBuilder.DropTable(
                name: "documents");

            migrationBuilder.DropTable(
                name: "imports");

            migrationBuilder.DropTable(
                name: "invoices");

            migrationBuilder.DropTable(
                name: "recurring_rules");

            migrationBuilder.DropTable(
                name: "residences");

            migrationBuilder.DropTable(
                name: "suppliers");

            migrationBuilder.DropTable(
                name: "categories");

            migrationBuilder.DropTable(
                name: "asp_net_users");
        }
    }
}
