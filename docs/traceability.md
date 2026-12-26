# Matriz de rastreabilidade

Checkpoint da implementação (ERS 18.3). Estados: Pendente, Em desenvolvimento, Implementado, Testado, Bloqueado, Futuro. **“Testado” só com execução real.** Em 20/12/2026 o backend foi restaurado (NuGet), as migrations `InitialCreate` e `Phase2Integrations` geradas e `dotnet build -c Release` passou sem avisos; `dotnet test` contra PostgreSQL 16 local: **96/96 unitários e 54/54 de integração passando** (inclui a fase 2: leitura automática de faturas e a importação pelo Gmail com conector simulado, CT-22). CT-01 passou depois que a validade do token de recuperação passou a seguir o `IClock` da aplicação (`ClockTokenProvider`). Os 36 testes do frontend (Vitest), lint, typecheck e build do Next passaram em 20/12/2026. E2E Playwright executado em 20/12/2026 (desktop e mobile, API + worker + PostgreSQL 16 locais, Gmail simulado): 10 passando e 2 ignorados de propósito (a verificação de CT-26 roda só no projeto desktop, que já varia as larguras), inclusive `import-extraction.spec.ts`, `gmail-integration.spec.ts` e `responsive-a11y.spec.ts`. A conexão com o Google real não foi executada (exige credenciais OAuth do titular da instalação). Docker Compose e CI ainda não foram executados.

## Requisitos funcionais

| ID | Fase | Componente | Arquivo/endpoint | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|---|
| RF-001 | 1 | Conta | POST /auth/register · AuthEndpoints | CT-01 | Testado | Aceite da política registrado; categorias iniciais criadas. CT-01 (Register_login_logout_and_password_reset): `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-002 | 1 | Conta | POST /auth/login | CT-01 | Testado | Erro genérico; lockout; rate limit. CT-01 (Register_login_logout_and_password_reset): `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-003 | 1 | Conta | POST /auth/logout · DbTicketStore | CT-01 | Testado | Ticket no servidor removido no logout (teste dedicado). Logout_invalidates_session_on_server: `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-004 | 1 | Conta | forgot/reset-password · FileEmailSender | CT-01 | Testado | Token de uso único, 1 h (expiração pelo IClock da aplicação, ClockTokenProvider; testado com 59 min válido e 2 h expirado); caixa local; sem token em log. CT-01 (Register_login_logout_and_password_reset): `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-005 | 1 | Conta | PATCH /profile · /profile/password · /profile/email(+confirm) | — | Implementado | Troca de senha encerra sessões; e-mail exige link. Sem teste automatizado dedicado. |
| RF-006 | 1 | Privacidade | /privacy/requests · PrivacyProcessor · AccountEraser | CT-20 | Testado | Reautenticação, confirmação textual, estado auditado. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-007 | 2 | Conta | — | — | Futuro | MFA e gestão de sessões ativas (tabela auth_sessions já existe). |
| RF-008 | 1 | Organização | /residences · ResidenceService | CT-21 | Testado | Residência padrão única (índice parcial). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-009 | 1 | Organização | CategoryService.InitialFor | CT-01 | Testado | 9 categorias por titular no cadastro. CT-01 (Register_login_logout_and_password_reset): `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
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
| RF-033 | 2 | Extração | /app/importacoes/{id} · features/imports/extraction.tsx | CT-23 · extraction.test.tsx | Testado | Sugestões preenchem só campos vazios do rascunho; nada é confirmado sozinho; códigos lidos são mantidos na confirmação (só mascarados na tela). Vitest e E2E `import-extraction.spec.ts` (desktop e mobile) em 20/12/2026: passaram. |
| RF-034 | 2 | Importação | POST /imports/{id}/retry · snapshot `extracted_fields` | CT-23 · ExtractionFlowTests | Em desenvolvimento | Status da leitura (PENDENTE…TEMPO_ESGOTADO) e reprocessamento idempotente. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. Fila também recebe anexos do Gmail (RF-039), com origem e remetente. |
| RF-035 | 2 | Importação | DocumentTextReader (protegido, corrompido, limite de páginas, tempo) | CT-12 · CT-23 · ExtractionFlowTests | Em desenvolvimento | PDF ilegível fica em revisão com motivo e não trava a fila. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. PDF protegido por senha e limite de páginas: mapeados, sem teste automatizado. |
| RF-036 | 2 | Extração | — | — | Futuro |  |
| RF-037 | 2 | E-mail | POST /integrations/gmail/connect · GET /integrations/gmail/callback · GmailConnector · gmail-card.tsx | CT-22 · GmailIntegrationTests · GmailConnectorTests · gmail-card.test.tsx | Implementado | Ação expressa, explicação do acesso antes de conectar, escopo `gmail.messages.readonly` + `openid email`, PKCE S256, `state` de uso único (hash, 10 min, mesmo titular). Fluxo completo com conector simulado: `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou; E2E `gmail-integration.spec.ts` (desktop e mobile) passou. Leitura das respostas do Google testada com respostas gravadas. **Consentimento e troca de código com o Google real não executados** (sem credenciais OAuth no ambiente). |
| RF-038 | 2 | E-mail | /integrations/{id}/rules · IntegrationRule · PATCH /integrations/{id} (`initialDays`) | CT-22 · IntegrationRuleTests | Testado | Remetente exato ou domínio exato (sem subdomínio), termos de assunto, período inicial (1–365 dias); regra conferida localmente; validação impede operadores na busca. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou. |
| RF-039 | 2 | E-mail | EmailSyncProcessor · Import.FromEmail | CT-22 | Testado | Uma importação por anexo PDF/PNG/JPG, origem GMAIL, remetente, data e ids externos; corpo e links nunca lidos; mesma validação de arquivo do upload; DMARC reprovado pelo Gmail não é baixado. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou. |
| RF-040 | 2 | E-mail | POST /integrations/{id}/sync · jobs `email.sync`/`email.schedule` | CT-22 | Testado | Manual e periódica opt-in (6 h); cursor `synced_through` com 1 dia de sobreposição; teto por execução; backoff em falha transitória sem avançar o cursor; dedupe por mensagem/anexo e por SHA-256. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou. |
| RF-041 | 2 | E-mail | GET /integrations · gmail-card.tsx · notificação INTEGRACAO | CT-22 · gmail-card.test.tsx | Testado | Status, conta mascarada, última sincronização, importadas/aguardando revisão, erros acionáveis; revogação → REQUER_RECONEXAO com notificação. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou; Vitest e E2E passaram. |
| RF-042 | 2 | E-mail | POST /integrations/{id}/disconnect · AccountEraser | CT-22 | Testado | Revoga no Google (best-effort), apaga o token, cancela `email.sync` pendentes, opção de descartar revisões pendentes; exclusão da conta também revoga; exportação sem tokens. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16, conector simulado): passou. |
| RF-043 | 1 | Pagamento | GET /invoices/{id}/payment-options · PaymentPanel | CT-13 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-044 | 1 | Pagamento | PaymentCodeValidator | CT-13, unit | Testado | CRC Pix conferido com o exemplo oficial do BR Code e códigos sintéticos executados no ambiente;. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-045 | 1 | Pagamento | POST /payment-code/reveal · CopyCodeModal | CT-13 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-046 | 1 | Pagamento | POST /payments/manual | CT-14 | Testado | Rótulo “Pagamento informado” (frontend testado). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-047 | 1 | Pagamento | POST /payments/{id}/reverse-record | CT-16 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-048 | 1 | Pagamento | Índice único parcial + xmin | CT-15 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RF-049 | 1 | Pagamento | Seleção e resumo na lista (frontend) | — | Implementado | Sem Pix único nem execução em lote. Sem teste automatizado. |
| RF-050 | 2 | Pagamento | — | — | Futuro | Mock de pagamento não implementado (PAYMENT_MOCK_ENABLED sem efeito). |
| RF-051 | 3 | Integrações | IInvoiceProvider · /integrations/providers · ProviderSyncProcessor (`provider.sync`) · SimulatedDdaProvider · PluggyProvider · BoletoCodes · provider-card.tsx | ProviderIntegrationTests · SimulatedProviderTests · PluggyProviderTests · BoletoCodesTests · provider-card.test.tsx · provider-integration.spec.ts | Em desenvolvimento | Base pronta (ADR-0012): capacidades declaradas, consentimento obrigatório, credencial cifrada, uma importação em revisão por fatura em aberto, deduplicação, falha/revogação/desconexão, LGPD. Verificado com o **DDA simulado** (boletos fictícios, só Development): `dotnet test` em 26/12/2026 (xUnit + PostgreSQL 16) passou; E2E `provider-integration.spec.ts` (desktop e mobile) passou. **Nenhum parceiro de DDA contratado**; sem parceiro, a tela mostra "Indisponível". Open Finance pelo acesso pessoal gratuito do Pluggy Passport (ADR-0013): faturas de cartão para revisão e aviso de conta paga por código de boleto; restrito ao e-mail configurado. Testado com respostas gravadas no formato da OpenAPI oficial e ponta a ponta com o simulado (`dotnet test` em 26/12/2026: passou). **Chamada real ao Pluggy não executada** (sem credenciais no ambiente). |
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
| RNF-02 | Segurança | Identity, lockout, rate limit, enumeração | CT-01 | Testado | Cadastro com e-mail existente: mensagem neutra (ver security.md). CT-01 (Register_login_logout_and_password_reset): `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-03 | Autorização | Escopo por titular em consultas, arquivos, exports, jobs | CT-02 | Testado | `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-04 | Segurança | Validação servidor, EF parametrizado, sem SSRF, redirect interno | CT-30 | Implementado | Redirect pós-login só para /app (frontend). CT-30 parcial (CSRF e rotas privadas) passou em 20/12/2026. |
| RNF-05 | Segurança | Assinatura, tamanho, armazenamento privado | CT-11 | Testado | Antimalware não configurado. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-06 | Privacidade | Sem CPF/endereço obrigatório; referências mascaradas | — | Implementado |  |
| RNF-07 | Privacidade | Data Protection, logs redigidos | CT-13 · CT-22 | Testado | Refresh token do Gmail cifrado em propósito próprio, fora de logs, respostas e exportação (teste lê a coluna bruta). `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-08 | LGPD | Aviso, aceite, exportação/exclusão | CT-20 | Testado | Validação jurídica pendente. `dotnet test` em 20/12/2026 (xUnit + PostgreSQL 16): passou. |
| RNF-09 | Usabilidade | pt-BR, BRL, responsivo 360–1440 px | CT-26 · responsive-a11y.spec.ts | Testado | 20/12/2026: 21 telas em 360, 768, 1024 e 1440 px revisadas por captura e sem rolagem horizontal; corrigidos tabela de contas (768–1279 px), cartões com nomes longos e formulário de revisão em meia tela. Verificação automática no E2E (`responsive-a11y.spec.ts`): passou. Campos de data nativos aparecem no formato do idioma do navegador. |
| RNF-10 | Acessibilidade | Labels, teclado, foco, status textual | CT-26, unit · responsive-a11y.spec.ts | Implementado | 20/12/2026: axe (WCAG 2.0/2.1/2.2 A e AA) sem violações graves ou críticas nas 21 telas e 4 larguras; navegação por Tab com link “Pular para o conteúdo” e foco visível. Corrigidos: menu da conta sem nome no celular, gráficos ocultos mas focáveis, calendário com papel de grade incompleto, nomes de botões sem o texto visível, “Não lida” não anunciado. Falta revisão manual com leitor de tela e zoom de 200%. |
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
| RNF-22 | Qualidade | Testes de regras críticas | — | Em desenvolvimento | Backend executado em 20/12/2026: 67/67 unitários, 28/28 integração. Cobertura não medida. |

## Próximos passos (checkpoint)

1. ~~Restaurar pacotes, commitar `packages.lock.json` e a migration `InitialCreate`~~ (feito em 20/12/2026).
2. ~~`dotnet build -c Release` e correção dos erros de compilação~~ (feito em 20/12/2026).
3. ~~Resolver a verificação de token expirado em CT-01~~ (feito em 20/12/2026: o token de recuperação passou a usar o `IClock`; CT-01 passa).
4. ~~Subir API + frontend e executar o E2E Playwright (desktop e mobile)~~ (feito em 20/12/2026: 6/6). Revisão visual e automática de acessibilidade (CT-26) feita em 20/12/2026; falta só a revisão com leitor de tela e zoom de 200%.
5. Teste de carga (CT-27) e de restauração de backup (CT-28).
6. Fase 2: o responsável autorizou em 20/12/2026 começar pela etapa 2 (leitura automática no upload manual), já implementada. Pendente: testar OCR num host com tesseract, testes para PDF protegido e limite de páginas, e as etapas de Gmail.
