# Arquitetura

Monólito modular (ERS 9.1), sem microsserviços prematuros. API e worker são processos separados que compartilham as mesmas camadas.

```mermaid
flowchart TB
    U[Titular] --> W[Next.js - mesma origem]
    W -- "/api/v1 (rewrite)" --> A[ASP.NET Core API]
    A --> D[(PostgreSQL)]
    A --> S[Armazenamento privado de documentos]
    A --> J[(Tabela jobs)]
    J --> K[Worker .NET]
    K --> D
    K --> S
    K -. Fase 2 .-> O[OCR isolado]
    K -. Fase 2 .-> G[Gmail OAuth]
    A -. Fases 3/4 .-> P[Parceiro autorizado]
```

## Camadas (backend)

| Projeto | Responsabilidade |
|---|---|
| `CentralPay.Domain` | Entidades, invariantes e transições (fatura, recorrência, pagamento informado), validadores de linha digitável (boleto bancário e arrecadação FEBRABAN) e Pix copia e cola (TLV/CRC16), regras monetárias e de competência. Sem dependências externas. |
| `CentralPay.Application` | Casos de uso (serviços por módulo), DTOs, validação, portas (`IClock`, `ICurrentUser`, `IDocumentStorage`, `IEmailSender`, `IJobQueue`, `IUserDirectory`, `IAccountEraser`, `IAppDbContext`), geradores de recorrência e alertas, exportação CSV, privacidade. |
| `CentralPay.Infrastructure` | EF Core/PostgreSQL (`AppDbContext`, filtros globais por titular, FKs compostas, convenção snake_case, criptografia de colunas), Identity, armazenamento local, e-mail (arquivo/SMTP), fila de jobs com lease, ticket store de sessão. |
| `CentralPay.Api` | Endpoints REST `/api/v1` (minimal APIs por módulo), autenticação/autorização, CSRF, rate limit, Problem Details, idempotência, health checks, OpenAPI (Development), comandos `migrate` e `seed-demo`. |
| `CentralPay.Worker` | Agenda jobs periódicos (recorrências, alertas por fuso do titular, limpeza) e processa a fila (privacidade). Escopo de sistema explícito. |

## Frontend

- `app/`: rotas (públicas em `(public)`, privadas em `app/`), conforme o mapa 7.1.
- `features/`: telas por domínio (contas, importações, recorrências, painel, configurações).
- `components/`: primitivos acessíveis (campos com label/erro associados, modal `<dialog>`, badges textuais, toasts com `aria-live`).
- `lib/`: cliente HTTP (CSRF, Problem Details, Idempotency-Key, downloads autenticados), tipos dos contratos, formatação pt-BR, hooks TanStack Query com invalidação por chave.
- O servidor é a fonte de verdade; não há `localStorage` como banco. O filtro de competência/residência do cabeçalho é preferência de UI em `sessionStorage`.

## Fluxos principais

1. **Nova conta (UC-02)**: `POST /invoices` cria RASCUNHO (Idempotency-Key) → `POST /invoices/{id}/confirm` valida RN-04 e duplicidade (exata bloqueia, semelhante pede revisão) → ABERTA entra nos totais.
2. **Importação (UC-03)**: upload valida assinatura/tamanho/hash → cria `imports` + `documents` + fatura RASCUNHO (fora dos totais) → revisão lado a lado → confirmação cria conta ou preenche previsão (RN-15).
3. **Recorrência (UC-05)**: modelo mensal → previsão idempotente por (titular, modelo, competência) com índice único → revisão/confirmação.
4. **Pagamento informado (UC-04)**: opções de pagamento validam códigos; cópia exige confirmação e gera evento; registro manual com valor igual ao vigente, índice único parcial de registro ativo e `xmin` como token de concorrência.
5. **Jobs**: `jobs` com `unique_key`; reivindicação com `FOR UPDATE SKIP LOCKED` + lease; falha com backoff exponencial até `max_attempts`.
