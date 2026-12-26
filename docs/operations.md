# Operação

## Ambientes

| Ambiente | Banco | E-mail | Observações |
|---|---|---|---|
| Desenvolvimento | PostgreSQL local ou Compose | arquivo (`data/dev-mailbox`) ou Mailpit | `Database:MigrateOnStartup=true` em `appsettings.Development.json` |
| Teste | `centralpay_test` recriado a cada execução | arquivo temporário | relógio controlado; dados sintéticos |
| Produção | PostgreSQL gerenciado (ex.: Railway) | SMTP do provedor | `Auth:SecureCookies=true`, HTTPS obrigatório, migrations como tarefa de release |

## Configuração (variáveis)

`ConnectionStrings__Default` (ou `DATABASE_URL` no formato `postgres://`), `DataProtection__KeysPath`, `Storage__RootPath`, `Documents__MaxBytes`, `Email__Mode` (`File`/`Smtp`), `Email__SmtpHost/Port/User/Password/From`, `Email__PublicBaseUrl`, `Auth__SecureCookies`, `RateLimit__AuthPerMinute`, `RateLimit__GlobalPerMinute`, `ReverseProxy__KnownProxies`, `ReverseProxy__TrustPrivateNetworks`, `Worker__PollIntervalSeconds`, `Worker__LeaseMinutes`, `Gmail__Mode` (`Google`/`Fake`, este só em Development), `Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RedirectUri`, `Gmail__MaxMessagesPerSync`, `Gmail__SyncIntervalHours`, `Providers__EnableSimulated` (DDA simulado, recusado fora de Development), `Providers__InitialDays`, `Providers__SyncIntervalHours`, `Providers__MaxBillsPerSync`, `Pluggy__ClientId`, `Pluggy__ClientSecret`, `Pluggy__ItemIds`, `Pluggy__OwnerEmail` (acesso pessoal do Pluggy Passport; com Client ID e algo faltando, a partida avisa quais chaves faltam e o provedor fica indisponível), `Pluggy__TimeoutSeconds`. Frontend: `API_INTERNAL_URL` (lido no build do Next para o rewrite; requer novo build ao mudar).

Feature flags `EXTRACTION_ENABLED`, `EMAIL_SYNC_ENABLED`, `PAYMENT_MOCK_ENABLED` estão reservadas e **sem efeito**. A leitura automática é configurada em `Extraction:` e o Gmail só fica disponível com `Gmail:ClientId/ClientSecret/RedirectUri` preenchidos. Nenhum pagamento real pode ser ativado por variável de ambiente (RN-20).

## Migrations

- Gerar: `dotnet ef migrations add <Nome> --project src/CentralPay.Infrastructure --startup-project src/CentralPay.Api --output-dir Persistence/Migrations`.
- Aplicar em release: `dotnet CentralPay.Api.dll migrate` (serviço `migrate` no Compose). Fazer backup antes de alterações destrutivas; preferir *forward fix* a rollback.
- CI verifica `has-pending-model-changes`.

## Jobs

O worker agenda a cada hora `recurrences:{hora}` e `alerts:{hora}` (lembretes calculados no fuso de cada titular, idempotentes por `dedupe_key`) `email-schedule:{hora}` (enfileira `email.sync` para integrações do Gmail e `provider.sync` para provedores de faturas, quando a consulta periódica está ligada e vencida) e diariamente `cleanup:{dia}` (exportações expiradas e chaves de idempotência > 24 h). Solicitações de privacidade geram `privacy:{id}`. Jobs com falha seguem backoff (30 s, 60 s, ... até 1 h) e terminam em `FALHA` após `max_attempts`. Consulta útil: `SELECT type, status, attempts, last_error_code FROM jobs WHERE status <> 'CONCLUIDO' ORDER BY run_at;`

Na partida, API e worker registram `Provedores de faturas: ...` (ou "nenhum contratado").

Várias instâncias de worker são seguras (`SKIP LOCKED` + lease).

## Health e observabilidade

`/health/live` (processo) e `/health/ready` (banco) retornam apenas `{status}`. Logs em JSON no stdout com `X-Request-Id` propagado (o cliente pode enviar; senão é gerado). Métricas detalhadas e tracing: a definir com o provedor (OpenTelemetry recomendado).

## Backup e restauração (RNF-16, proposta)

- Banco: backup diário (snapshot do provedor ou `pg_dump -Fc`), retenção 7–30 dias; meta inicial RPO 24 h / RTO 4 h, sujeita ao plano contratado.
- Anexos e chaves: o volume de documentos e o diretório de chaves **precisam** de backup junto com o banco (sem as chaves, códigos de pagamento criptografados ficam ilegíveis).
- Teste de restauração (CT-28): restaurar em banco vazio, rodar `migrate`, conferir contagens de `invoices`, `documents` e a abertura de um anexo. **Ainda não executado.**

## Deploy sugerido

Railway para API, worker e PostgreSQL (volume persistente ou armazenamento S3 privado para anexos — não usar disco efêmero) e frontend no mesmo domínio via proxy/rewrite (preferível a Vercel em domínio separado, por causa dos cookies). Nenhum deploy foi feito nesta entrega.
