# Matriz de rastreabilidade

Checkpoint da implementação (ERS 18.3). Estados: Pendente, Em desenvolvimento, Implementado, Testado, Bloqueado, Futuro. **“Testado” só com execução real.** Em 20/12/2026 o backend foi restaurado (NuGet), a migration `InitialCreate` gerada e `dotnet build -c Release` passou sem avisos; `dotnet test` contra PostgreSQL 16 local: **67/67 unitários e 27/28 de integração passando** (inclui a etapa 2 da fase 2, leitura automática de faturas). A falha restante é a verificação de token de recuperação expirado em CT-01: o `DataProtectorTokenProvider` do Identity usa o relógio do sistema, e o teste avança só o `IClock`; por isso os requisitos que dependem apenas de CT-01 continuam “Implementado”. Os 31 testes do frontend (Vitest), lint, typecheck e build do Next passaram em 20/12/2026. E2E (Playwright), Docker Compose e CI ainda não foram executados.

## Requisitos funcionais

| ID | Fase | Componente | Arquivo/endpoint | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|---|
| RF-001 | 1 | Conta | POST /auth/register · AuthEndpoints | CT-01 | Implementado | Aceite da política registrado; categorias iniciais criadas. CT-01 executado em 20/12/2026: falhou só na expiração do token de recuperação (o Identity usa o relógio do sistema, não o IClock do teste); as etapas anteriores (cadastro, 9 categorias, logout, erro genérico de login, token reutilizado) passaram. |
| RF-002 | 1 | Conta | POST /auth/login | CT-01 | Implementado | Erro genérico; lockout; rate limit. CT-01 executado em 20/12/2026: falhou só na expiração do token de recuperação (o Identity usa o relógio do sistema, não o IClock do teste); as etapas anteriores (cadastro, 9 categorias, logout, erro genérico de login, token reutilizado) passaram. |
| RF-003 | 1 | Conta | POST /auth/logout · DbTicketStore | CT-01 | Testado | Ticket no servidor removido no logout (teste dedicado). Logout_invalidates_session_on_server: `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-004 | 1 | Conta | forgot/reset-password · FileEmailSender | CT-01 | Implementado | Token de uso único, 1 h; caixa local; sem token em log. CT-01 executado em 20/12/2026: falhou só na expiração do token de recuperação (o Identity usa o relógio do sistema, não o IClock do teste); as etapas anteriores (cadastro, 9 categorias, logout, erro genérico de login, token reutilizado) passaram. |
| RF-005 | 1 | Conta | PATCH /profile · /profile/password · /profile/email(+confirm) | — | Implementado | Troca de senha encerra sessões; e-mail exige link. Sem teste automatizado dedicado. |
| RF-006 | 1 | Privacidade | /privacy/requests · PrivacyProcessor · AccountEraser | CT-20 | Testado | Reautenticação, confirmação textual, estado auditado. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-007 | 2 | Conta | — | — | Futuro | MFA e gestão de sessões ativas (tabela auth_sessions já existe). |
| RF-008 | 1 | Organização | /residences · ResidenceService | CT-21 | Testado | Residência padrão única (índice parcial). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-009 | 1 | Organização | CategoryService.InitialFor | CT-01 | Implementado | 9 categorias por titular no cadastro. CT-01 executado em 20/12/2026: falhou só na expiração do token de recuperação (o Identity usa o relógio do sistema, não o IClock do teste); as etapas anteriores (cadastro, 9 categorias, logout, erro genérico de login, token reutilizado) passaram. |
| RF-010 | 1 | Organização | /categories (+archive) | CT-21 | Testado | Somente arquivamento. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-011 | 1 | Organização | /suppliers | CT-02 | Testado | Website só HTTPS; referência mascarada. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-012 | 1 | Organização | /suppliers (search, archive) | CT-21 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-013 | 1 | Faturas/Dashboard | /invoices, /dashboard, /calendar filtros | CT-04 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-014 | 1 | Faturas | POST /invoices | CT-03 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-015 | 1 | Faturas | InvoiceFields (doc, linha, Pix, notas, anexo) | CT-03 | Testado | Código não exigido. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-016 | 1 | Faturas | Invoice/ParseInput/LinkGuard | CT-03, unit | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-017 | 1 | Faturas | GET /invoices · invoice-list.tsx | CT-04 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-018 | 1 | Faturas | GET /invoices/{id}(+events) · invoice-detail.tsx | CT-29 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-019 | 1 | Faturas | PATCH /invoices/{id} · Invoice.Update | CT-05, unit | Testado | Quitada: só descrição/observações. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-020 | 1 | Faturas | POST /invoices/{id}/cancel | CT-06 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-021 | 1 | Faturas | DueStatus derivado · StateBadge | CT-07 | Testado | Frontend: StateBadge testado (Vitest). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-022 | 1 | Recorrência | /recurrences · RecurringRule | CT-08 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-023 | 1 | Recorrência | RecurrenceGenerator + índice único | CT-08 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-024 | 1 | Recorrência | pause/resume; edição só futura | CT-08 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-025 | 1 | Recorrência | Invoice.CreateForecast | CT-09 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-026 | 1 | Faturas | InvoiceService.FindDuplicatesAsync | CT-10 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-027 | 1 | Faturas | POST /invoices/{id}/duplicate | — | Implementado | Duplicar implementado; “arquivar fatura” não implementado (não há estado de arquivamento de fatura na RN-06; usar cancelamento). |
| RF-028 | 1 | Documentos | FileInspector · LocalDocumentStorage · /documents | CT-11 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-029 | 1 | Importação | /imports · ImportService | CT-12 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-030 | 1 | Documentos | DELETE /documents/{id} | Documents_attach_download_and_protect_evidence | Testado | Bloqueia remoção de comprovante de quitação ativa. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-031 | 2 | Extração | DocumentTextReader (PdfPig) · InvoiceTextParser · job `import.extract` | CT-23 · ExtractionTests · ExtractionFlowTests | Em desenvolvimento | PDF com texto: vencimento, valor, competência, linha/código, Pix, nº do documento, CNPJ. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. OCR (tesseract/pdftoppm) implementado, desligado por padrão e **não testado**. |
| RF-032 | 2 | Extração | InvoiceTextParser.AddReconciled · ExtractionPanel | CT-23 · ExtractionTests | Testado | Origem (texto/código/OCR), página e confiança por campo; código e texto concordando = alta, divergência ou fonte única = conferir. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-033 | 2 | Extração | /app/importacoes/{id} · features/imports/extraction.tsx | CT-23 · extraction.test.tsx | Testado | Sugestões preenchem só campos vazios do rascunho; nada é confirmado sozinho; códigos lidos são mantidos na confirmação (só mascarados na tela). Vitest + upload real no navegador em 20/12/2026. |
| RF-034 | 2 | Importação | POST /imports/{id}/retry · snapshot `extracted_fields` | CT-23 · ExtractionFlowTests | Em desenvolvimento | Status da leitura (PENDENTE…TEMPO_ESGOTADO) e reprocessamento idempotente. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. Fila por e-mail ainda futura. |
| RF-035 | 2 | Importação | DocumentTextReader (protegido, corrompido, limite de páginas, tempo) | CT-12 · CT-23 · ExtractionFlowTests | Em desenvolvimento | PDF ilegível fica em revisão com motivo e não trava a fila. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. PDF protegido por senha e limite de páginas: mapeados, sem teste automatizado. |
| RF-036 | 2 | Extração | — | — | Futuro |  |
| RF-037 | 2 | E-mail | — | CT-22 | Futuro | Integrações exibidas como indisponíveis. |
| RF-038 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-039 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-040 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-041 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-042 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-043 | 1 | Pagamento | GET /invoices/{id}/payment-options · PaymentPanel | CT-13 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-044 | 1 | Pagamento | PaymentCodeValidator | CT-13, unit | Testado | CRC Pix conferido com o exemplo oficial do BR Code e códigos sintéticos executados no ambiente;. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-045 | 1 | Pagamento | POST /payment-code/reveal · CopyCodeModal | CT-13 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-046 | 1 | Pagamento | POST /payments/manual | CT-14 | Testado | Rótulo “Pagamento informado” (frontend testado). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-047 | 1 | Pagamento | POST /payments/{id}/reverse-record | CT-16 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-048 | 1 | Pagamento | Índice único parcial + xmin | CT-15 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-049 | 1 | Pagamento | Seleção e resumo na lista (frontend) | — | Implementado | Sem Pix único nem execução em lote. Sem teste automatizado. |
| RF-050 | 2 | Pagamento | — | — | Futuro | Mock de pagamento não implementado (PAYMENT_MOCK_ENABLED sem efeito). |
| RF-051 | 3 | Integrações | — | — | Futuro |  |
| RF-052 | 4 | Pagamento | — | — | Futuro | Depende de parceiro homologado. |
| RF-053 | 4 | Pagamento | Não implementado | CT-24 | Futuro | Depende de parceiro homologado. |
| RF-054 | 4 | Pagamento | — | CT-24 | Futuro |  |
| RF-055 | 4 | Pagamento | — | CT-24/25 | Futuro |  |
| RF-056 | 4 | Pagamento | — | CT-24 | Futuro |  |
| RF-057 | 4 | Pagamento | — | CT-25 | Futuro |  |
| RF-058 | 4 | Pagamento | — | — | Futuro |  |
| RF-059 | 4 | Pagamento | — | CT-25 | Futuro |  |
| RF-060 | 1 | Dashboard | GET /dashboard · dashboard-page.tsx | CT-17 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-061 | 1 | Dashboard | Gráficos Recharts + tabelas acessíveis | CT-17 | Testado | Clique abre lista filtrada. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-062 | 1 | Dashboard | upcoming/overdue | CT-07 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-063 | 1 | Calendário | GET /calendar · calendar-page.tsx | CT-17 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-064 | 1 | Notificações | AlertGenerator · /notifications · preferências | CT-18 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-065 | 1 | Notificações | dedupe_key único; só ABERTA com vencimento | CT-18 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-066 | 1 | Relatórios | GET /reports/invoices.csv | CT-19, unit | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-067 | 2 | Notificações | Preferência email_enabled persistida, desabilitada | — | Futuro |  |
| RF-068 | 2 | Dashboard | — | — | Futuro |  |
| RF-069 | 3 | Relatórios | — | — | Futuro | Indicado como indisponível em Relatórios. |
| RF-070 | 1 | Histórico | invoice_events · HistoryCard | CT-29 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |

## Regras de negócio

| ID | Componente | Implementação | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|
| RN-01 | Isolamento | Filtros + FKs compostas | CT-02 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-02 | Dinheiro | decimal/numeric(14,2); strings canônicas; soma em centavos no frontend | unit | Testado | Frontend testado (Vitest);. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-03 | Datas | DateOnly; TimeZones.Today; timestamptz | unit | Testado | Mês corrente por fuso testado no frontend;. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-04 | Faturas | Invoice.Confirm + check constraint | CT-03 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-05 | Faturas | Competência nunca alterada automaticamente | — | Implementado | Por construção. |
| RN-06 | Faturas | InvoiceState | unit | Testado | QUITADA_CONFIRMADA reservado (futuro). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-07 | Faturas | GetDueStatus/DueStatusFor | CT-07 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-08 | Dashboard | Totais só com efetivas | CT-09/17 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-09 | Dashboard | DashboardService | CT-17 | Testado | Informado e confirmado discriminados. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-10 | Pagamento | Valor igual ao vigente; revisão com motivo | CT-14 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-11 | Pagamento | Cancelar quitada bloqueado | CT-14 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-12 | Pagamento | Avisos de conferência; sem afirmar legitimidade | CT-13 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-13 | Faturas | EXATA bloqueia / SEMELHANTE confirma após revisão | CT-10 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-14 | Recorrência | Uma previsão por competência; último dia do mês | CT-08 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-15 | Importação | Associação à previsão | teste integração | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-16 | Organização | LinkGuard (novos vínculos) | CT-21 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-17 | Privacidade | Exclusão em cascata; retenção | CT-20 | Testado | Política de retenção de backups pendente. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-18 | Pagamento | Seleção múltipla sem lote | — | Implementado | Lote real é futuro. |
| RN-19 | Faturas | xmin + rowVersion/If-Match | CT-05 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RN-20 | Pagamento | Nenhuma função de pagamento real existe | — | Implementado | Por construção. |

## Requisitos não funcionais

| ID | Categoria | Implementação | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|
| RNF-01 | Segurança | Cookies HttpOnly/Secure/SameSite, antiforgery, HTTPS em produção | CT-30 | Implementado | HTTPS depende do deploy. CT-30 parcial (CSRF e rotas privadas) passou em 20/12/2026. |
| RNF-02 | Segurança | Identity, lockout, rate limit, enumeração | CT-01 | Implementado | Cadastro com e-mail existente: mensagem neutra (ver security.md). CT-01 executado em 20/12/2026: falhou só na expiração do token de recuperação (o Identity usa o relógio do sistema, não o IClock do teste); as etapas anteriores (cadastro, 9 categorias, logout, erro genérico de login, token reutilizado) passaram. |
| RNF-03 | Autorização | Escopo por titular em consultas, arquivos, exports, jobs | CT-02 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-04 | Segurança | Validação servidor, EF parametrizado, sem SSRF, redirect interno | CT-30 | Implementado | Redirect pós-login só para /app (frontend). CT-30 parcial (CSRF e rotas privadas) passou em 20/12/2026. |
| RNF-05 | Segurança | Assinatura, tamanho, armazenamento privado | CT-11 | Testado | Antimalware não configurado. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-06 | Privacidade | Sem CPF/endereço obrigatório; referências mascaradas | — | Implementado |  |
| RNF-07 | Privacidade | Data Protection, logs redigidos | CT-13 | Testado | Tokens OAuth: fase 2. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-08 | LGPD | Aviso, aceite, exportação/exclusão | CT-20 | Testado | Validação jurídica pendente. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-09 | Usabilidade | pt-BR, BRL, responsivo 360–1440 px | CT-26 | Implementado | Layout responsivo construído; revisão visual em navegador não realizada. |
| RNF-10 | Acessibilidade | Labels, teclado, foco, status textual | CT-26, unit | Implementado | StateBadge testado; auditoria WCAG pendente. |
| RNF-11 | Desempenho | Índices, paginação, agregações | CT-27 | Pendente | Teste de carga não executado. |
| RNF-12 | Desempenho | Paginação 20/100, índices, sem N+1 (NameLookup) | CT-04 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-13 | Resiliência | Fila persistente, retry limitado, backoff, lease | teste integração | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-14 | Integridade | Transações (SaveChanges), constraints | CT-15 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-15 | Observabilidade | Logs JSON, X-Request-Id, health checks | — | Implementado | Métricas detalhadas pendentes. |
| RNF-16 | Backup | Procedimento documentado | CT-28 | Pendente | Restauração não executada. |
| RNF-17 | Manutenibilidade | Camadas, lint, testes, README, portas com mocks | — | Implementado | Conectores mock são fase 2. |
| RNF-18 | Portabilidade | Docker Compose, GitHub Actions | — | Implementado | Não executados no ambiente de geração. |
| RNF-19 | Compatibilidade | Navegadores modernos | — | Pendente | Sem teste cruzado de navegadores. |
| RNF-20 | Seg. operacional | gitleaks, npm audit, dotnet vulnerable no CI | CT-30 | Implementado | CI não executado ainda. |
| RNF-21 | Conf. financeira | Informado ≠ confirmado; sem pagamento real | CT-14 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-22 | Qualidade | Testes de regras críticas | — | Em desenvolvimento | Backend executado em 20/12/2026: 67/67 unitários, 27/28 integração (ver CT-01). Cobertura não medida. |

## Próximos passos (checkpoint)

1. ~~Restaurar pacotes, commitar `packages.lock.json` e a migration `InitialCreate`~~ (feito em 20/12/2026).
2. ~~`dotnet build -c Release` e correção dos erros de compilação~~ (feito em 20/12/2026).
3. Resolver a verificação de token expirado em CT-01 (tornar a expiração testável com o relógio da aplicação ou ajustar o teste) e então marcar RF-001/002/004/009 e RNF-02 como “Testado”.
4. Subir API + frontend e executar o E2E Playwright (desktop e mobile); revisão visual 360 px / desktop (CT-26).
5. Teste de carga (CT-27) e de restauração de backup (CT-28).
6. Fase 2: o responsável autorizou em 20/12/2026 começar pela etapa 2 (leitura automática no upload manual), já implementada. Pendente: testar OCR num host com tesseract, testes para PDF protegido e limite de páginas, e as etapas de Gmail.
