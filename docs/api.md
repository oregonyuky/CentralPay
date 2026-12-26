# API REST — `/api/v1`

JSON UTF-8, nomes em camelCase, enums como texto. Valores monetários são **strings decimais canônicas** (`"1680.40"`); competência `"AAAA-MM"`; datas civis `"AAAA-MM-DD"`; instantes em ISO-8601 UTC. OpenAPI em `/openapi/v1.json` (ambiente Development).

## Autenticação e CSRF

- Sessão por cookie `cp.session` (HttpOnly, SameSite=Lax, Secure em produção). O ticket fica no servidor (`auth_sessions`).
- Toda requisição não segura (`POST/PATCH/PUT/DELETE`) exige `X-CSRF-TOKEN`, obtido em `GET /auth/csrf` (o token é vinculado à identidade: renove após login, cadastro e logout). Falha: `400 CSRF_INVALIDO`.
- Rotas privadas sem sessão: `401 NAO_AUTENTICADO`.

## Erros (RFC 7807 Problem Details)

```json
{ "status": 400, "title": "...", "code": "VALIDACAO", "message": "Há campos inválidos...", "fieldErrors": { "amount": ["Informe um valor maior que zero."] }, "traceId": "..." }
```

| Status | Uso |
|---|---|
| 400 | dados inválidos (`VALIDACAO`, erros por campo), CSRF |
| 401 | sem sessão / credenciais inválidas (mensagem genérica) |
| 404 | recurso inexistente **ou de outro titular** (não revela existência) |
| 409 | conflitos: `CONFLITO_CONCORRENCIA`, `POSSIVEL_DUPLICIDADE` (com `details`), `DUPLICIDADE_EXATA`, `QUITACAO_DUPLICADA`, `IDEMPOTENCIA_CONFLITO`, `DOCUMENTO_DUPLICADO`, `DOCUMENTO_EM_USO` |
| 413 / 415 | upload acima do limite / tipo ou conteúdo incompatível |
| 422 | regra semântica sem campo associado (ex.: `FATURA_QUITADA`, `CODIGO_INVALIDO`, `TRANSICAO_INVALIDA`) |
| 429 | rate limit |

## Paginação e filtros

Listas: `{ items, page, pageSize, totalItems, totalPages }`; `pageSize` padrão 20, máximo 100.

`GET /invoices` aceita (allowlist): `page, pageSize, sort=dueDate|amount|createdAt, direction=asc|desc, q, month=AAAA-MM, view=efetivas|rascunhos|previsoes|canceladas|todas (padrão efetivas), state=ABERTA,QUITADA_INFORMADA..., dueStatus=ATRASADA|VENCE_HOJE|EM_DIA|SEM_VENCIMENTO, source=MANUAL|IMPORTACAO|RECORRENCIA, residenceId, categoryId, supplierId`.

## Concorrência e idempotência

- `PATCH /invoices/{id}` envia o **conjunto completo** de campos editáveis e `rowVersion` (ou `If-Match`). Versão desatualizada → `409 CONFLITO_CONCORRENCIA`. Linha digitável/Pix vazios mantêm o código atual; use `clearPaymentLine`/`clearPixPayload` para remover. Alterar o valor de fatura ABERTA exige `reason`.
- `Idempotency-Key` aceito em `POST /invoices`, `/invoices/{id}/confirm`, `/invoices/{id}/payments/manual`, `/payments/{pid}/reverse-record`, `/imports/{id}/confirm`. Mesma chave + mesmo conteúdo → mesma resposta (cabeçalho `Idempotent-Replayed: true`); conteúdo diferente → `409 IDEMPOTENCIA_CONFLITO`. Constraints e transações continuam sendo a proteção final.

## Endpoints do MVP

| Método | Rota | Função |
|---|---|---|
| GET | /auth/csrf | Token CSRF |
| POST | /auth/register | Cadastro `{name,email,password,acceptPolicy}` (cria categorias iniciais) |
| POST | /auth/login · /auth/logout | Sessão |
| GET | /auth/me | Perfil atual |
| POST | /auth/forgot-password | Sempre 202 (não revela existência) |
| POST | /auth/reset-password | `{email,token,newPassword}`; token de uso único, 1 h |
| PATCH | /profile | `{name,timeZone}` |
| POST | /profile/password · /profile/email · /profile/email/confirm | Troca de senha (encerra sessões) e de e-mail (confirmação por link) |
| GET, POST | /residences | `?includeArchived=true` |
| GET, PATCH | /residences/{id} | `{name,address,isDefault}` |
| POST | /residences/{id}/archive | |
| GET, POST | /categories · PATCH /categories/{id} · POST /categories/{id}/archive | |
| GET, POST | /suppliers (`?search=`) · GET, PATCH /suppliers/{id} · POST /suppliers/{id}/archive | Referência de cliente mascarada na lista |
| GET, POST | /invoices | Lista filtrada / cria RASCUNHO |
| GET, PATCH | /invoices/{id} | Detalhe (códigos mascarados) / edição |
| POST | /invoices/{id}/confirm | `{rowVersion?, acknowledgeDuplicates}` |
| POST | /invoices/{id}/cancel | `{reason}` |
| POST | /invoices/{id}/duplicate | Novo rascunho sem códigos/evidências (RF-027) |
| GET | /invoices/{id}/events | Histórico |
| GET | /invoices/{id}/payment-options | Validação dos códigos, valor esperado, avisos |
| POST | /invoices/{id}/payment-code/reveal | `{kind: BOLETO|PIX}`; só código válido de fatura ABERTA; gera evento `CODIGO_COPIADO` |
| POST | /invoices/{id}/payments/manual | `{amount,paidOn,method,evidenceDocumentId?}` → “Pagamento informado” |
| POST | /invoices/{id}/payments/{paymentId}/reverse-record | `{reason}`; não reverte transação bancária |
| GET, POST | /invoices/{id}/documents | multipart `file` + `purpose=INVOICE|RECEIPT` |
| GET | /documents/{id}/download | Download autorizado (`attachment`, `nosniff`) |
| DELETE | /documents/{id} | Bloqueado se for comprovante de quitação ativa |
| GET, POST | /recurrences · GET, PATCH /recurrences/{id} · POST pause/resume | |
| GET, POST | /imports | Fila (inclui `source`, `sender`, `receivedAt` para anexos do Gmail) / upload multipart `file` |
| GET | /imports/{id} | Detalhe, rascunho e previsões para associação |
| POST | /imports/{id}/confirm | Campos + `forecastInvoiceId?` + `acknowledgeDuplicates` |
| POST | /imports/{id}/discard | Remove rascunho e arquivo |
| GET | /integrations | Estado do Gmail (status, conta mascarada, última sincronização, contagens, regras). Nunca traz tokens |
| POST | /integrations/gmail/connect | Gera `state` + PKCE e devolve `{authorizationUrl}` |
| GET | /integrations/gmail/callback?state&code&error | Retorno do Google (navegação de topo): troca o código e **redireciona** para `/app/integracoes?gmail=conectado` ou `?gmail=erro&motivo=CODIGO` |
| PATCH | /integrations/{id} | `{syncEnabled?, initialDays? (1–365)}` |
| POST, PATCH, DELETE | /integrations/{id}/rules · /integrations/{id}/rules/{ruleId} | `{senderPattern, supplierId, subjectTerms?, active?}`; duplicata → 409 `REGRA_DUPLICADA` |
| POST | /integrations/{id}/sync | 202; enfileira `email.sync`. `?full=true` busca de novo o período inicial inteiro (sem duplicar). 409 `INTEGRACAO_INATIVA` / `SEM_REGRAS` |
| POST | /integrations/{id}/disconnect | `{discardPendingImports}`; revoga no Google, apaga o token, cancela sincronizações pendentes |
| GET | /integrations/providers | Provedores de faturas desta instalação (fase 3): `key`, `name`, `kind` (DDA/FORNECEDOR), `capabilities`, `coverage`, `consentText`, `isSimulated`, `revokesRemotely` (falso no Pluggy: revoga-se no Passport) e a `connection` do titular (status, conta mascarada, última consulta e contagens). Lista vazia quando nenhum parceiro está contratado. Acessos pessoais (Pluggy) só aparecem para o e-mail configurado. Nunca traz a credencial |
| POST | /integrations/providers/{key}/connect | `{consent: true}` obrigatório (senão 400 com erro em `consent`); conecta e enfileira a primeira consulta. Chave desconhecida → 404 |
| PATCH | /integrations/providers/{key} | `{syncEnabled?, initialDays? (1–365)}` |
| POST | /integrations/providers/{key}/sync | 202; enfileira `provider.sync`. `?full=true` busca de novo o período inteiro (sem duplicar). 409 `INTEGRACAO_INATIVA` |
| POST | /integrations/providers/{key}/disconnect | `{discardPendingImports}`; revoga no provedor, apaga a credencial, cancela consultas pendentes |
| GET | /dashboard?month&residenceId&categoryId&supplierId | Totais RN-09, vencidas, próximos 7 dias, categorias, 6 meses, previsões |
| GET | /calendar?month&residenceId | Vencimentos por dia |
| GET | /notifications?unreadOnly · POST /notifications/{id}/read · POST /notifications/read-all | |
| GET, PATCH | /notification-preferences | `{daysBefore:[7,3,1], inAppEnabled}` |
| GET | /reports/invoices.csv | Mesmos filtros de `/invoices` |
| GET, POST | /privacy/requests | `{type: EXPORT|DELETE, password, confirmation:"EXCLUIR"}` (reautenticação) |
| GET | /privacy/requests/{id}/download | Exportação JSON (expira em 7 dias) |
| GET | /health/live · /health/ready | Status mínimo (fora de `/api/v1`) |

### Exemplo

```http
POST /api/v1/invoices
X-CSRF-TOKEN: ...
Idempotency-Key: 6f1c...

{ "residenceId": "UUID", "supplierId": "UUID", "categoryId": "UUID", "description": "Energia elétrica - dezembro",
  "competence": "2026-12", "dueDate": "2026-12-23", "amount": "300.00", "currency": "BRL" }
```

Resposta `201` com `id`, `state: "RASCUNHO"`, `rowVersion`. O titular, o estado e a origem são definidos pelo servidor.

## Formato do CSV (RF-066)

UTF-8 com BOM, separador `;`, fim de linha CRLF. Colunas: `id;fornecedor;categoria;residencia;descricao;competencia;vencimento;valor;moeda;situacao;situacao_vencimento;origem;numero_documento;pago_em;metodo_pagamento;registro_pagamento`. Datas `AAAA-MM-DD`; valores com vírgula decimal e sem milhar (`1680,40`). Células de texto iniciadas por `= + - @ TAB CR | %` recebem apóstrofo. Códigos de pagamento não são exportados. Limite: 10.000 linhas.
