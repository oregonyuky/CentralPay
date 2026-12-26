# Dicionário de dados

Convenções (ERS 10.1): nomes snake_case; UUID v7 como chave; `owner_user_id` obrigatório e indexado em toda entidade privada, com FK para `asp_net_users` (`ON DELETE CASCADE`); `created_at`/`updated_at` em `timestamptz`; dinheiro em `numeric(14,2)`; competência em `date` no dia 1 (check constraint); enums persistidos como texto.

**Titularidade no banco:** cada entidade privada tem chave alternativa `(id, owner_user_id)` e as referências entre entidades privadas são FKs compostas `(x_id, owner_user_id) → (id, owner_user_id)` (`fk_*_same_owner`). Assim é impossível, mesmo por bug na aplicação, vincular a fatura de A a um fornecedor de B.

| Tabela | Campos principais | Restrições relevantes |
|---|---|---|
| `asp_net_users` (Identity) | id (uuid), name, email/normalized_email (único), password_hash (Identity, hash adaptativo), time_zone_id, account_status (ATIVA/EXCLUSAO_PENDENTE), policy_accepted_at, policy_version, lockout_* | — |
| `auth_sessions` | user_id, ticket (bytea protegido via Data Protection), expires_at, last_seen_at | cascade com usuário |
| `residences` | name, address, is_default, archived_at | único parcial: uma padrão ativa por titular |
| `categories` | name, normalized_name, color, icon, archived_at | único parcial (titular, nome normalizado) entre ativas |
| `suppliers` | name, category_id, customer_reference, official_website (somente HTTPS), archived_at | FK composta categoria |
| `recurring_rules` | residence_id, supplier_id, category_id, description, nominal_due_day (1–31), amount_type (FIXO/VARIAVEL), fixed_amount, start_month, end_month, active, next_generation_month | checks de dia, valor e meses no dia 1 |
| `invoices` | residence_id, supplier_id, category_id, recurring_rule_id, description, competence, issue_date, due_date, amount, currency, state, source, external_document_number, payment_line 🔒, pix_payload 🔒, notes, confirmed_at, cancelled_at, cancellation_reason; `xmin` como row version | único parcial (titular, regra, competência); checks: valor > 0, moeda BRL, competência dia 1, campos obrigatórios quando efetiva; índices (titular, competência, estado), (titular, vencimento), (titular, fornecedor) |
| `payment_records` | invoice_id, amount, paid_on, method, evidence_document_id, origin (MANUAL/PROVIDER), state (ACTIVE/REVERSED), declared_by, reversed_at, reversal_reason | **único parcial: um ACTIVE por fatura**; valor > 0 |
| `invoice_events` | invoice_id, actor_type, actor_id, event_type, reason, metadata (jsonb redigido), occurred_at | append-only lógico |
| `documents` | invoice_id, import_id, original_name, storage_key (único, aleatório), mime_type, size_bytes, sha256, purpose (INVOICE/RECEIPT), scan_state, deletion_at | índice (titular, sha256, finalidade) para deduplicação **somente dentro do titular** |
| `imports` | source, status, external_message_id, external_attachment_id, source_scope, sha256, error_code, invoice_id, document_id, extracted_fields (jsonb, fase 2), integration_id, external_sender, external_received_at (Gmail) | único parcial de identidade externa |
| `integrations` | type (GMAIL/PROVEDOR), provider_key (chave do provedor de faturas, fase 3), status (PENDENTE/ATIVA/REQUER_RECONEXAO/DESCONECTADA), account_reference (mascarada), encrypted_tokens (refresh token ou credencial do provedor, cifrados), scopes, consent_at, disconnected_at, last_sync_at, synced_through (cursor), last_error_code, sync_enabled, initial_days, pending_state_hash, pending_verifier (cifrado), pending_expires_at | único (titular, tipo, provider_key) com NULLS NOT DISTINCT; único parcial em pending_state_hash |
| `integration_rules` | integration_id, sender_pattern (endereço ou `@domínio`), subject_terms, supplier_id, active | único (integração, remetente, termos); FKs compostas com o titular |
| `notifications` | invoice_id, kind, title, message, scheduled_for, read_at, delivered_at, dedupe_key | único (titular, dedupe_key) |
| `notification_preferences` | days_before (int[]), in_app_enabled, email_enabled | único por titular |
| `privacy_requests` | type (EXPORT/DELETE), status, requested_at, resolved_at, reason_code, result_storage_key, result_expires_at | — |
| `jobs` | type, payload (jsonb, somente IDs), status, run_at, attempts, max_attempts, lease_until, last_error_code, unique_key | único (unique_key); índice (status, run_at) |
| `idempotency_records` | key, scope, request_hash, response_status, response_body, completed_at | único (titular, key); limpeza diária > 24 h |

🔒 = criptografado na aplicação com ASP.NET Data Protection (propósito `CentralPay.PaymentData.v1`), chaves fora do banco. Não é consultável por SQL; deduplicação por código é feita em memória sobre candidatos filtrados.

`imports.document_id` e `documents.import_id` formam uma referência circular opcional; o documento é criado apontando para a importação e a importação guarda o id do documento sem FK (evita ciclo de constraints, ERS 10.2).

Tabelas das fases 2–4 (`integrations`, `payment_intents`, `provider_events`) **não foram criadas** no MVP.
