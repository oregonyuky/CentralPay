# Matriz de rastreabilidade

Checkpoint da implementação (ERS 18.3). Estados: Pendente, Em desenvolvimento, Implementado, Testado, Bloqueado, Futuro. **Nenhum item está como “Testado”**: no ambiente de geração o NuGet estava bloqueado, então os testes do backend foram escritos mas não executados; os 26 testes do frontend (Vitest), lint, typecheck e build do Next foram executados com sucesso e são citados como evidência quando cobrem o requisito.

## Requisitos funcionais

| ID | Fase | Componente | Arquivo/endpoint | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|---|
| RF-001 | 1 | Conta | POST /auth/register · AuthEndpoints | CT-01 | Implementado | Aceite da política registrado; categorias iniciais criadas. teste escrito, não executado (NuGet bloqueado) |
| RF-002 | 1 | Conta | POST /auth/login | CT-01 | Implementado | Erro genérico; lockout; rate limit. teste escrito, não executado (NuGet bloqueado) |
| RF-003 | 1 | Conta | POST /auth/logout · DbTicketStore | CT-01 | Implementado | Ticket no servidor removido no logout (teste dedicado). teste escrito, não executado (NuGet bloqueado) |
| RF-004 | 1 | Conta | forgot/reset-password · FileEmailSender | CT-01 | Implementado | Token de uso único, 1 h; caixa local; sem token em log. teste escrito, não executado (NuGet bloqueado) |
| RF-005 | 1 | Conta | PATCH /profile · /profile/password · /profile/email(+confirm) | — | Implementado | Troca de senha encerra sessões; e-mail exige link. Sem teste automatizado dedicado. |
| RF-006 | 1 | Privacidade | /privacy/requests · PrivacyProcessor · AccountEraser | CT-20 | Implementado | Reautenticação, confirmação textual, estado auditado. teste escrito, não executado (NuGet bloqueado) |
| RF-007 | 2 | Conta | — | — | Futuro | MFA e gestão de sessões ativas (tabela auth_sessions já existe). |
| RF-008 | 1 | Organização | /residences · ResidenceService | CT-21 | Implementado | Residência padrão única (índice parcial). teste escrito, não executado (NuGet bloqueado) |
| RF-009 | 1 | Organização | CategoryService.InitialFor | CT-01 | Implementado | 9 categorias por titular no cadastro. teste escrito, não executado (NuGet bloqueado) |
| RF-010 | 1 | Organização | /categories (+archive) | CT-21 | Implementado | Somente arquivamento. teste escrito, não executado (NuGet bloqueado) |
| RF-011 | 1 | Organização | /suppliers | CT-02 | Implementado | Website só HTTPS; referência mascarada. teste escrito, não executado (NuGet bloqueado) |
| RF-012 | 1 | Organização | /suppliers (search, archive) | CT-21 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-013 | 1 | Faturas/Dashboard | /invoices, /dashboard, /calendar filtros | CT-04 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-014 | 1 | Faturas | POST /invoices | CT-03 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-015 | 1 | Faturas | InvoiceFields (doc, linha, Pix, notas, anexo) | CT-03 | Implementado | Código não exigido. teste escrito, não executado (NuGet bloqueado) |
| RF-016 | 1 | Faturas | Invoice/ParseInput/LinkGuard | CT-03, unit | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-017 | 1 | Faturas | GET /invoices · invoice-list.tsx | CT-04 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-018 | 1 | Faturas | GET /invoices/{id}(+events) · invoice-detail.tsx | CT-29 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-019 | 1 | Faturas | PATCH /invoices/{id} · Invoice.Update | CT-05, unit | Implementado | Quitada: só descrição/observações. teste escrito, não executado (NuGet bloqueado) |
| RF-020 | 1 | Faturas | POST /invoices/{id}/cancel | CT-06 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-021 | 1 | Faturas | DueStatus derivado · StateBadge | CT-07 | Implementado | Frontend: StateBadge testado (Vitest). Backend: teste escrito, não executado (NuGet bloqueado) |
| RF-022 | 1 | Recorrência | /recurrences · RecurringRule | CT-08 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-023 | 1 | Recorrência | RecurrenceGenerator + índice único | CT-08 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-024 | 1 | Recorrência | pause/resume; edição só futura | CT-08 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-025 | 1 | Recorrência | Invoice.CreateForecast | CT-09 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-026 | 1 | Faturas | InvoiceService.FindDuplicatesAsync | CT-10 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-027 | 1 | Faturas | POST /invoices/{id}/duplicate | — | Implementado | Duplicar implementado; “arquivar fatura” não implementado (não há estado de arquivamento de fatura na RN-06; usar cancelamento). |
| RF-028 | 1 | Documentos | FileInspector · LocalDocumentStorage · /documents | CT-11 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-029 | 1 | Importação | /imports · ImportService | CT-12 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-030 | 1 | Documentos | DELETE /documents/{id} | — | Implementado | Bloqueia remoção de comprovante de quitação ativa. teste escrito, não executado (NuGet bloqueado) |
| RF-031 | 2 | Extração | — | CT-23 | Futuro |  |
| RF-032 | 2 | Extração | — | CT-23 | Futuro |  |
| RF-033 | 2 | Extração | Tela de revisão lado a lado já usada na importação manual | CT-23 | Futuro | Revisão manual existe; extração não. |
| RF-034 | 2 | Importação | Fila com status (parcial: REVISAO/CONCLUIDO/FALHA) | CT-23 | Futuro | Reprocessamento depende da extração. |
| RF-035 | 2 | Importação | Hash por titular já implementado no MVP | CT-12 | Futuro | PDF protegido/corrompido: tratamento completo na fase 2. |
| RF-036 | 2 | Extração | — | — | Futuro |  |
| RF-037 | 2 | E-mail | — | CT-22 | Futuro | Integrações exibidas como indisponíveis. |
| RF-038 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-039 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-040 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-041 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-042 | 2 | E-mail | — | CT-22 | Futuro |  |
| RF-043 | 1 | Pagamento | GET /invoices/{id}/payment-options · PaymentPanel | CT-13 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-044 | 1 | Pagamento | PaymentCodeValidator | CT-13, unit | Implementado | CRC Pix conferido com o exemplo oficial do BR Code e códigos sintéticos executados no ambiente; suíte xUnit teste escrito, não executado (NuGet bloqueado) |
| RF-045 | 1 | Pagamento | POST /payment-code/reveal · CopyCodeModal | CT-13 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-046 | 1 | Pagamento | POST /payments/manual | CT-14 | Implementado | Rótulo “Pagamento informado” (frontend testado). Backend: teste escrito, não executado (NuGet bloqueado) |
| RF-047 | 1 | Pagamento | POST /payments/{id}/reverse-record | CT-16 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-048 | 1 | Pagamento | Índice único parcial + xmin | CT-15 | Implementado | teste escrito, não executado (NuGet bloqueado) |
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
| RF-060 | 1 | Dashboard | GET /dashboard · dashboard-page.tsx | CT-17 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-061 | 1 | Dashboard | Gráficos Recharts + tabelas acessíveis | CT-17 | Implementado | Clique abre lista filtrada. teste escrito, não executado (NuGet bloqueado) |
| RF-062 | 1 | Dashboard | upcoming/overdue | CT-07 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-063 | 1 | Calendário | GET /calendar · calendar-page.tsx | CT-17 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-064 | 1 | Notificações | AlertGenerator · /notifications · preferências | CT-18 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-065 | 1 | Notificações | dedupe_key único; só ABERTA com vencimento | CT-18 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-066 | 1 | Relatórios | GET /reports/invoices.csv | CT-19, unit | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RF-067 | 2 | Notificações | Preferência email_enabled persistida, desabilitada | — | Futuro |  |
| RF-068 | 2 | Dashboard | — | — | Futuro |  |
| RF-069 | 3 | Relatórios | — | — | Futuro | Indicado como indisponível em Relatórios. |
| RF-070 | 1 | Histórico | invoice_events · HistoryCard | CT-29 | Implementado | teste escrito, não executado (NuGet bloqueado) |

## Regras de negócio

| ID | Componente | Implementação | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|
| RN-01 | Isolamento | Filtros + FKs compostas | CT-02 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-02 | Dinheiro | decimal/numeric(14,2); strings canônicas; soma em centavos no frontend | unit | Implementado | Frontend testado (Vitest); backend teste escrito, não executado (NuGet bloqueado) |
| RN-03 | Datas | DateOnly; TimeZones.Today; timestamptz | unit | Implementado | Mês corrente por fuso testado no frontend; backend teste escrito, não executado (NuGet bloqueado) |
| RN-04 | Faturas | Invoice.Confirm + check constraint | CT-03 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-05 | Faturas | Competência nunca alterada automaticamente | — | Implementado | Por construção. |
| RN-06 | Faturas | InvoiceState | unit | Implementado | QUITADA_CONFIRMADA reservado (futuro). teste escrito, não executado (NuGet bloqueado) |
| RN-07 | Faturas | GetDueStatus/DueStatusFor | CT-07 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-08 | Dashboard | Totais só com efetivas | CT-09/17 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-09 | Dashboard | DashboardService | CT-17 | Implementado | Informado e confirmado discriminados. teste escrito, não executado (NuGet bloqueado) |
| RN-10 | Pagamento | Valor igual ao vigente; revisão com motivo | CT-14 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-11 | Pagamento | Cancelar quitada bloqueado | CT-14 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-12 | Pagamento | Avisos de conferência; sem afirmar legitimidade | CT-13 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-13 | Faturas | EXATA bloqueia / SEMELHANTE confirma após revisão | CT-10 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-14 | Recorrência | Uma previsão por competência; último dia do mês | CT-08 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-15 | Importação | Associação à previsão | teste integração | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-16 | Organização | LinkGuard (novos vínculos) | CT-21 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-17 | Privacidade | Exclusão em cascata; retenção | CT-20 | Implementado | Política de retenção de backups pendente. teste escrito, não executado (NuGet bloqueado) |
| RN-18 | Pagamento | Seleção múltipla sem lote | — | Implementado | Lote real é futuro. |
| RN-19 | Faturas | xmin + rowVersion/If-Match | CT-05 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RN-20 | Pagamento | Nenhuma função de pagamento real existe | — | Implementado | Por construção. |

## Requisitos não funcionais

| ID | Categoria | Implementação | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|
| RNF-01 | Segurança | Cookies HttpOnly/Secure/SameSite, antiforgery, HTTPS em produção | CT-30 | Implementado | HTTPS depende do deploy. teste escrito, não executado (NuGet bloqueado) |
| RNF-02 | Segurança | Identity, lockout, rate limit, enumeração | CT-01 | Implementado | Cadastro com e-mail existente: mensagem neutra (ver security.md). teste escrito, não executado (NuGet bloqueado) |
| RNF-03 | Autorização | Escopo por titular em consultas, arquivos, exports, jobs | CT-02 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RNF-04 | Segurança | Validação servidor, EF parametrizado, sem SSRF, redirect interno | CT-30 | Implementado | Redirect pós-login só para /app (frontend). teste escrito, não executado (NuGet bloqueado) |
| RNF-05 | Segurança | Assinatura, tamanho, armazenamento privado | CT-11 | Implementado | Antimalware não configurado. teste escrito, não executado (NuGet bloqueado) |
| RNF-06 | Privacidade | Sem CPF/endereço obrigatório; referências mascaradas | — | Implementado |  |
| RNF-07 | Privacidade | Data Protection, logs redigidos | CT-13 | Implementado | Tokens OAuth: fase 2. teste escrito, não executado (NuGet bloqueado) |
| RNF-08 | LGPD | Aviso, aceite, exportação/exclusão | CT-20 | Implementado | Validação jurídica pendente. |
| RNF-09 | Usabilidade | pt-BR, BRL, responsivo 360–1440 px | CT-26 | Implementado | Layout responsivo construído; revisão visual em navegador não realizada. |
| RNF-10 | Acessibilidade | Labels, teclado, foco, status textual | CT-26, unit | Implementado | StateBadge testado; auditoria WCAG pendente. |
| RNF-11 | Desempenho | Índices, paginação, agregações | CT-27 | Pendente | Teste de carga não executado. |
| RNF-12 | Desempenho | Paginação 20/100, índices, sem N+1 (NameLookup) | CT-04 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RNF-13 | Resiliência | Fila persistente, retry limitado, backoff, lease | teste integração | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RNF-14 | Integridade | Transações (SaveChanges), constraints | CT-15 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RNF-15 | Observabilidade | Logs JSON, X-Request-Id, health checks | — | Implementado | Métricas detalhadas pendentes. |
| RNF-16 | Backup | Procedimento documentado | CT-28 | Pendente | Restauração não executada. |
| RNF-17 | Manutenibilidade | Camadas, lint, testes, README, portas com mocks | — | Implementado | Conectores mock são fase 2. |
| RNF-18 | Portabilidade | Docker Compose, GitHub Actions | — | Implementado | Não executados no ambiente de geração. |
| RNF-19 | Compatibilidade | Navegadores modernos | — | Pendente | Sem teste cruzado de navegadores. |
| RNF-20 | Seg. operacional | gitleaks, npm audit, dotnet vulnerable no CI | CT-30 | Implementado | CI não executado ainda. |
| RNF-21 | Conf. financeira | Informado ≠ confirmado; sem pagamento real | CT-14 | Implementado | teste escrito, não executado (NuGet bloqueado) |
| RNF-22 | Qualidade | Testes de regras críticas | — | Em desenvolvimento | Backend escrito sem execução; cobertura não medida. |

## Próximos passos (checkpoint)

1. Em ambiente com NuGet: `dotnet restore`, commit dos `packages.lock.json`, gerar e commitar a migration `InitialCreate` (ADR-0006).
2. `dotnet build -c Release` (avisos como erro) e corrigir eventuais erros de compilação das camadas não compiladas.
3. `dotnet test` (unitários + integração com PostgreSQL) e atualizar esta matriz para “Testado” somente com evidência.
4. Subir API + frontend e executar o E2E Playwright (desktop e mobile); revisão visual 360 px / desktop (CT-26).
5. Teste de carga (CT-27) e de restauração de backup (CT-28).
6. Somente após conclusão verificável do MVP e autorização do responsável: fase 2.
