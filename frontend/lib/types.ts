// Tipos espelhando os contratos REST (docs/api.md). Valores monetários são strings canônicas ("1680.40").

export type InvoiceState =
  | "RASCUNHO"
  | "PREVISTA"
  | "ABERTA"
  | "QUITADA_INFORMADA"
  | "QUITADA_CONFIRMADA"
  | "CANCELADA";

export type DueStatus = "SEM_VENCIMENTO" | "EM_DIA" | "VENCE_HOJE" | "ATRASADA" | "NAO_APLICAVEL";
export type InvoiceSource = "MANUAL" | "IMPORTACAO" | "RECORRENCIA";
export type PaymentMethod = "PIX" | "BOLETO" | "TRANSFERENCIA" | "DEBITO_AUTOMATICO" | "CARTAO" | "DINHEIRO" | "OUTRO";
export type AmountType = "FIXO" | "VARIAVEL";

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}

export interface Me {
  id: string;
  name: string;
  email: string;
  timeZone: string;
  emailConfirmed: boolean;
  policyVersion: string;
  policyAcceptedAt: string;
}

export interface Residence {
  id: string;
  name: string;
  address: string | null;
  isDefault: boolean;
  isArchived: boolean;
  archivedAt: string | null;
}

export interface Category {
  id: string;
  name: string;
  color: string | null;
  icon: string | null;
  isArchived: boolean;
}

export interface Supplier {
  id: string;
  name: string;
  categoryId: string;
  categoryName: string;
  customerReferenceMasked: string | null;
  customerReference: string | null;
  officialWebsite: string | null;
  isArchived: boolean;
}

export interface InvoiceListItem {
  id: string;
  description: string;
  residenceId: string | null;
  residenceName: string | null;
  supplierId: string | null;
  supplierName: string | null;
  categoryId: string | null;
  categoryName: string | null;
  categoryColor: string | null;
  competence: string | null;
  dueDate: string | null;
  amount: string | null;
  currency: string;
  state: InvoiceState;
  dueStatus: DueStatus;
  source: InvoiceSource;
  hasPaymentLine: boolean;
  hasPix: boolean;
  createdAt: string;
}

export interface PaymentRecord {
  id: string;
  amount: string;
  paidOn: string;
  method: PaymentMethod;
  origin: "MANUAL" | "PROVIDER";
  state: "ACTIVE" | "REVERSED";
  label: string;
  evidenceDocumentId: string | null;
  createdAt: string;
  reversedAt: string | null;
  reversalReason: string | null;
}

export interface DocumentInfo {
  id: string;
  originalName: string;
  mimeType: string;
  sizeBytes: number;
  purpose: "INVOICE" | "RECEIPT";
  origin: string;
  createdAt: string;
}

export interface InvoiceDetail {
  id: string;
  description: string;
  residenceId: string | null;
  residenceName: string | null;
  supplierId: string | null;
  supplierName: string | null;
  supplierWebsite: string | null;
  categoryId: string | null;
  categoryName: string | null;
  categoryColor: string | null;
  recurringRuleId: string | null;
  competence: string | null;
  issueDate: string | null;
  dueDate: string | null;
  amount: string | null;
  currency: string;
  state: InvoiceState;
  dueStatus: DueStatus;
  source: InvoiceSource;
  externalDocumentNumber: string | null;
  paymentLineMasked: string | null;
  pixPayloadMasked: string | null;
  notes: string | null;
  createdAt: string;
  updatedAt: string;
  confirmedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  rowVersion: number;
  activePayment: PaymentRecord | null;
  payments: PaymentRecord[];
  documents: DocumentInfo[];
}

export interface InvoiceEvent {
  id: string;
  eventType: string;
  actorType: "USUARIO" | "SISTEMA" | "WORKER";
  reason: string | null;
  metadata: string;
  occurredAt: string;
}

export interface DuplicateCandidate {
  id: string;
  description: string;
  competence: string | null;
  dueDate: string | null;
  amount: string | null;
  state: InvoiceState;
  matchKind: "EXATA" | "SEMELHANTE";
}

export interface CodeOption {
  available: boolean;
  valid: boolean;
  kind: string | null;
  masked: string | null;
  embeddedAmount: string | null;
  amountMatches: boolean | null;
  declaredPayeeName: string | null;
  errorMessage: string | null;
}

export interface PaymentOptions {
  invoiceId: string;
  expectedAmount: string | null;
  supplierName: string | null;
  officialWebsite: string | null;
  dueDate: string | null;
  state: InvoiceState;
  paymentLine: CodeOption;
  pix: CodeOption;
  canRegisterPayment: boolean;
  warnings: string[];
}

export interface RevealedCode {
  kind: string;
  code: string;
  expectedAmount: string | null;
  supplierName: string | null;
  warning: string;
}

export interface Recurrence {
  id: string;
  residenceId: string;
  residenceName: string | null;
  supplierId: string;
  supplierName: string | null;
  categoryId: string;
  categoryName: string | null;
  description: string;
  nominalDueDay: number;
  amountType: AmountType;
  fixedAmount: string | null;
  startMonth: string;
  endMonth: string | null;
  active: boolean;
  nextGenerationMonth: string;
  generatedCount: number;
}

export type ImportStatus = "RECEBIDO" | "PROCESSANDO" | "REVISAO" | "CONCLUIDO" | "DUPLICADO" | "FALHA";

export interface ImportItem {
  id: string;
  source: string;
  status: ImportStatus;
  errorCode: string | null;
  invoiceId: string | null;
  invoiceState: InvoiceState | null;
  invoiceDescription: string | null;
  document: DocumentInfo | null;
  createdAt: string;
  updatedAt: string;
  /** Leitura automática do documento (fase 2). Ausente em importações antigas. */
  extraction?: ExtractionSnapshot | null;
  /** Remetente e data de recebimento, quando veio do Gmail (fase 2). */
  sender?: string | null;
  receivedAt?: string | null;
}

export type ExtractionStatus = "PENDENTE" | "CONCLUIDA" | "SEM_TEXTO" | "PROTEGIDO" | "ILEGIVEL" | "LIMITE_PAGINAS" | "TEMPO_ESGOTADO" | "INDISPONIVEL";

export interface ExtractedField {
  name: "dueDate" | "amount" | "competence" | "paymentLine" | "pixPayload" | "externalDocumentNumber" | "issuerCnpj" | (string & {});
  /** Valor canônico; códigos de pagamento vêm sempre mascarados. */
  value: string;
  source: "TEXTO" | "CODIGO" | "OCR" | "PROVEDOR";
  confidence: "ALTA" | "MEDIA";
  page: number | null;
}

export interface ExtractionSnapshot {
  status: ExtractionStatus;
  usedOcr: boolean;
  fields: ExtractedField[];
  completedAt: string | null;
}

export interface ForecastOption {
  id: string;
  description: string;
  supplierName: string | null;
  competence: string | null;
  dueDate: string | null;
  amount: string | null;
}

export interface ImportDetail {
  import: ImportItem;
  draft: InvoiceDetail | null;
  forecasts: ForecastOption[];
}

export interface DueItem {
  id: string;
  description: string;
  supplierName: string | null;
  dueDate: string | null;
  amount: string | null;
  dueStatus: DueStatus;
}

export interface Dashboard {
  month: string;
  today: string;
  total: string;
  paid: string;
  paidInformed: string;
  paidConfirmed: string;
  pending: string;
  effectiveCount: number;
  paidCount: number;
  openCount: number;
  overdueCount: number;
  dueTodayCount: number;
  upcoming: DueItem[];
  overdue: DueItem[];
  byCategory: { categoryId: string | null; name: string; color: string | null; total: string; count: number }[];
  evolution: { month: string; total: string; paid: string; pending: string }[];
  forecasts: { count: number; withoutAmount: number; knownTotal: string; drafts: number };
}

export interface CalendarDay {
  date: string;
  total: string;
  items: { id: string; description: string; supplierName: string | null; amount: string | null; state: InvoiceState; dueStatus: DueStatus }[];
}

export interface CalendarData {
  month: string;
  today: string;
  days: CalendarDay[];
}

export interface NotificationItem {
  id: string;
  invoiceId: string | null;
  kind: "VENCIMENTO_PROXIMO" | "VENCE_HOJE" | "ATRASO" | "REVISAO_PENDENTE" | "INTEGRACAO";
  title: string;
  message: string;
  scheduledFor: string;
  readAt: string | null;
}

export interface NotificationList {
  page: Paged<NotificationItem>;
  unreadCount: number;
}

export interface NotificationPreferences {
  daysBefore: number[];
  inAppEnabled: boolean;
  emailEnabled: boolean;
  emailAvailable: boolean;
}

export interface PrivacyRequestItem {
  id: string;
  type: "EXPORT" | "DELETE";
  status: "SOLICITADA" | "PROCESSANDO" | "CONCLUIDA" | "FALHA";
  requestedAt: string;
  resolvedAt: string | null;
  reasonCode: string | null;
  downloadAvailable: boolean;
  resultExpiresAt: string | null;
}

export type IntegrationStatus = "NAO_CONECTADA" | "ATIVA" | "REQUER_RECONEXAO" | "DESCONECTADA";

export interface IntegrationRule {
  id: string;
  /** "faturas@empresa.com.br" ou "@empresa.com.br" (domínio inteiro). */
  senderPattern: string;
  subjectTerms: string | null;
  supplierId: string;
  supplierName: string | null;
  active: boolean;
}

/** Integração de e-mail (fase 2). Nunca traz tokens; a conta vem mascarada. */
export interface Integration {
  id: string | null;
  type: "GMAIL";
  status: IntegrationStatus;
  /** Servidor com credenciais do Google configuradas. */
  available: boolean;
  /** Caixa de teste (ambiente de desenvolvimento): nada sai para o Google. */
  testMode: boolean;
  accountReference: string | null;
  consentAt: string | null;
  lastSyncAt: string | null;
  /** Mensagens que a busca do Gmail devolveu (antes da conferência das regras). */
  lastSyncFound: number | null;
  /** Das encontradas, quantas foram recusadas só pelos termos do assunto. */
  lastSyncSubjectRejected: number | null;
  /** E-mails dos remetentes cadastrados encontrados na última sincronização. */
  lastSyncMessages: number | null;
  /** Faturas novas criadas na última sincronização. */
  lastSyncImported: number | null;
  /** Data a partir da qual a próxima sincronização vai buscar. */
  searchSince: string | null;
  lastErrorCode: string | null;
  syncEnabled: boolean;
  initialDays: number;
  syncIntervalHours: number;
  importedCount: number;
  pendingReviewCount: number;
  rules: IntegrationRule[];
}

// ---------- Provedores de faturas (fase 3) ----------

export type ProviderKind = "DDA" | "FORNECEDOR" | "OPEN_FINANCE";
export type ProviderCapability = "BOLETOS_REGISTRADOS" | "FATURAS_DE_CONSUMO" | "CODIGO_DE_PAGAMENTO" | "DOCUMENTO_PDF" | "SITUACAO_DE_PAGAMENTO" | "FATURAS_DE_CARTAO" | "PAGAMENTOS_REALIZADOS";

export interface ProviderConnection {
  id: string;
  status: IntegrationStatus;
  accountReference: string | null;
  consentAt: string | null;
  lastSyncAt: string | null;
  /** Faturas devolvidas pelo provedor na última consulta. */
  lastSyncFound: number | null;
  /** Das devolvidas, quantas estavam em aberto. */
  lastSyncOpen: number | null;
  /** Faturas novas que entraram na revisão. */
  lastSyncImported: number | null;
  /** Vencimentos a partir desta data na próxima consulta. */
  searchSince: string | null;
  lastErrorCode: string | null;
  syncEnabled: boolean;
  initialDays: number;
  importedCount: number;
  pendingReviewCount: number;
}

export interface InvoiceProvider {
  key: string;
  name: string;
  kind: ProviderKind;
  capabilities: ProviderCapability[];
  coverage: string;
  consentText: string;
  isSimulated: boolean;
  /** Desconectar revoga no próprio provedor. Falso no acesso pessoal do Pluggy: o titular revoga no Passport. */
  revokesRemotely: boolean;
  syncIntervalHours: number;
  connection: ProviderConnection | null;
}

