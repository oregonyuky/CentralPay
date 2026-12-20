# CentralPay — Central de Contas e Pagamentos Domésticos

Aplicação web para centralizar contas domésticas (água, energia, aluguel, internet, condomínio etc.): cadastro manual e importação de documentos, recorrências, dashboard mensal, calendário de vencimentos, lembretes, exportação CSV e **registro manual de pagamento informado**.

> **O MVP não movimenta dinheiro.** Pagamentos são feitos fora da aplicação (banco do titular) e registrados como “Pagamento informado”, nunca como “Confirmado pelo banco”. Integrações (Gmail, OCR, DDA, Open Finance, iniciação de pagamento) são fases futuras e aparecem como indisponíveis na interface.
>
> “CentralPay” é um nome provisório. Requisitos: [`ERS_CentralPay_v1.0.md`](ERS_CentralPay_v1.0.md).

## Estado desta entrega (leia antes de usar)

| Parte | Situação |
|---|---|
| Frontend (Next.js) | Implementado. **Verificado**: `lint`, `typecheck`, 26 testes unitários (Vitest) e `next build` passando. |
| Backend (C#/.NET 10) | Implementado (domínio, casos de uso, API, worker, testes). **Somente a camada de domínio foi compilada** no ambiente de geração: o acesso ao NuGet (`api.nuget.org`) estava bloqueado, então EF Core, Npgsql, Identity EF e xUnit não puderam ser baixados. |
| Testes do backend | Escritos (unitários + integração com PostgreSQL real), **não executados**. |
| Migrations EF Core | **Ainda não geradas** (exigem `dotnet-ef` e os pacotes). Gere com o comando da seção “Primeira execução”. |
| E2E (Playwright) | Escrito (`frontend/tests/e2e`), não executado (depende do backend). |
| Docker Compose / CI | Escritos, não executados aqui (sem daemon Docker no ambiente de geração). |

A matriz [`docs/traceability.md`](docs/traceability.md) registra requisito por requisito o que foi implementado e com que evidência. Nada está marcado como “Testado” sem execução real.

## Stack

| Camada | Tecnologia |
|---|---|
| Web | Next.js 16 (App Router), React 19, TypeScript 6, Tailwind CSS 4, TanStack Query, Recharts |
| API | ASP.NET Core 10 (minimal APIs por módulo), ASP.NET Core Identity, cookies + antiforgery |
| Persistência | PostgreSQL 16, Entity Framework Core 10 (Npgsql) |
| Assíncrono | Worker .NET com fila persistente em PostgreSQL (`FOR UPDATE SKIP LOCKED`, lease, backoff) |
| Testes | xUnit, WebApplicationFactory + PostgreSQL real; Vitest + Testing Library; Playwright |
| Infra local | Docker Compose (PostgreSQL, Mailpit, migrate, API, worker, frontend), GitHub Actions |

.NET 10 é o LTS atual (o .NET 8 saiu de suporte em novembro de 2026). Justificativas em [`docs/decisions`](docs/decisions).

## Estrutura

```
backend/   CentralPay.sln · src/{Domain,Application,Infrastructure,Api,Worker} · tests/{UnitTests,IntegrationTests,TestSupport}
frontend/  app/ (rotas) · components/ · features/ · lib/ · tests/{unit,e2e}
docs/      architecture · api · data-dictionary · security · operations · traceability · decisions/
fixtures/synthetic/  somente dados fictícios
```

## Primeira execução (local, sem Docker)

Pré-requisitos: .NET SDK 10, Node.js 22, PostgreSQL 16 e acesso ao NuGet/npm.

```bash
# 1) Banco
createuser -s centralpay && psql -c "ALTER USER centralpay PASSWORD 'centralpay'"
createdb -O centralpay centralpay && createdb -O centralpay centralpay_test

# 2) Backend: restaurar, gerar a migration inicial (uma única vez) e compilar
cd backend
dotnet restore
dotnet tool restore
dotnet ef migrations add InitialCreate --project src/CentralPay.Infrastructure --startup-project src/CentralPay.Api --output-dir Persistence/Migrations
dotnet build
dotnet test                                  # unitários + integração (usa CENTRALPAY_TEST_DB ou o padrão local)

# 3) API (aplica migrations em Development) e worker
dotnet run --project src/CentralPay.Api      # http://localhost:5080
dotnet run --project src/CentralPay.Worker   # em outro terminal

# 4) Dados de demonstração (opcional, fictícios, bloqueado em produção)
SEED_DEMO_PASSWORD='uma-senha-local-longa' dotnet run --project src/CentralPay.Api -- seed-demo

# 5) Frontend
cd ../frontend && npm ci && npm run dev      # http://localhost:3000
```

`API_INTERNAL_URL` (padrão `http://localhost:5080`) é lido **no build** do Next para o rewrite `/api/v1`; ao mudar o endereço da API, rode `npm run build` novamente (no Docker é um `build-arg`).

Em desenvolvimento, e-mails (recuperação de senha, troca de e-mail) são gravados em `backend/src/CentralPay.Api/data/dev-mailbox/*.eml`.

## Com Docker Compose

```bash
cp .env.example .env      # ajuste as senhas locais
docker compose up --build
```

Serviços: frontend `http://localhost:3000`, API `http://localhost:5080`, Mailpit `http://localhost:8025`, PostgreSQL `localhost:5432`. O serviço `migrate` aplica as migrations antes da API e do worker (exige a migration gerada no passo 2 acima).

## Comandos de verificação

| Objetivo | Comando |
|---|---|
| Lint frontend | `cd frontend && npm run lint` |
| Tipos frontend | `npm run typecheck` |
| Testes unitários frontend | `npm test` |
| Build frontend | `npm run build` |
| Build backend (avisos = erro) | `cd backend && dotnet build -c Release` |
| Testes backend | `dotnet test` |
| E2E | API + frontend rodando, depois `cd frontend && npx playwright test` |

## Segurança e privacidade (resumo)

Isolamento por titular em três camadas (consulta explícita, filtro global do EF e FKs compostas `(id, owner_user_id)` no banco); sessão por cookie HttpOnly com ticket no servidor (logout invalida); CSRF por token em cabeçalho; rate limit de login/recuperação; códigos de pagamento criptografados (Data Protection, chaves fora do banco), mascarados e revelados só por ação consciente com auditoria; uploads com validação de assinatura, tamanho e armazenamento privado; CSV com neutralização de fórmulas; logs sem dados sensíveis. Detalhes em [`docs/security.md`](docs/security.md).

## Fora do escopo do MVP

Pagamento real, carteira, custódia, captura de senhas bancárias, scraping de portais, Gmail/OCR (fase 2), DDA/Open Finance (fases 3–4), compartilhamento de residência e pagamentos parciais.
