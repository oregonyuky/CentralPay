import type { DueStatus, InvoiceState, PaymentMethod } from "./types";

const brl = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

/** Formata string canônica ("1680.40") como moeda brasileira. Sem float para cálculos. */
export function formatMoney(value: string | null | undefined): string {
  if (value === null || value === undefined || value === "") return "—";
  const n = Number(value);
  return Number.isFinite(n) ? brl.format(n) : "—";
}

/**
 * Converte entrada do usuário em string canônica com duas casas.
 * Aceita "1.680,40", "1680,40", "1680.40", "300". Retorna null se inválido.
 */
export function parseMoneyInput(input: string): string | null {
  let s = input.trim().replace(/^R\$\s*/i, "").replace(/\s/g, "");
  if (!s) return null;
  if (s.includes(",")) {
    if (!/^\d{1,3}(\.\d{3})*(,\d{1,2})?$/.test(s) && !/^\d+(,\d{1,2})?$/.test(s)) return null;
    s = s.replace(/\./g, "").replace(",", ".");
  } else if (/^\d{1,3}(\.\d{3})+$/.test(s)) {
    s = s.replace(/\./g, "");
  } else if (!/^\d+(\.\d{1,2})?$/.test(s)) {
    return null;
  }
  const [intPart = "", frac = ""] = s.split(".");
  const intClean = intPart.replace(/^0+(?=\d)/, "");
  if (intClean.length > 12) return null;
  return `${intClean}.${frac.padEnd(2, "0")}`;
}

/** Converte canônica em texto editável pt-BR ("1680.40" → "1680,40"). */
export function moneyToInput(value: string | null | undefined): string {
  return value ? value.replace(".", ",") : "";
}

/** Soma valores canônicos em centavos inteiros (sem erros de ponto flutuante). */
export function sumMoney(values: (string | null | undefined)[]): string {
  let cents = 0n;
  for (const v of values) {
    if (!v) continue;
    const [i = "0", f = "0"] = v.split(".");
    cents += BigInt(i) * 100n + BigInt(f.padEnd(2, "0").slice(0, 2));
  }
  const intPart = cents / 100n;
  const frac = (cents % 100n).toString().padStart(2, "0");
  return `${intPart}.${frac}`;
}

/** Data civil "AAAA-MM-DD" → "DD/MM/AAAA" sem conversão de fuso. */
export function formatDate(value: string | null | undefined): string {
  if (!value) return "—";
  const [y, m, d] = value.slice(0, 10).split("-");
  return y && m && d ? `${d}/${m}/${y}` : "—";
}

export function formatDateTime(value: string | null | undefined, timeZone = "America/Sao_Paulo"): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short", timeZone }).format(new Date(value));
}

const MONTHS = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];
const MONTHS_SHORT = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

export function formatMonth(month: string | null | undefined): string {
  if (!month) return "—";
  const [y, m] = month.split("-");
  const idx = Number(m) - 1;
  return MONTHS[idx] ? `${MONTHS[idx]} de ${y}` : month;
}

/** "Dezembro de 2026" — maiúscula só na primeira letra (o CSS capitalize afetaria o "de"). */
export function formatMonthTitle(month: string | null | undefined): string {
  const text = formatMonth(month);
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export function formatMonthShort(month: string): string {
  const [y, m] = month.split("-");
  const idx = Number(m) - 1;
  return MONTHS_SHORT[idx] ? `${MONTHS_SHORT[idx]}/${y?.slice(2)}` : month;
}

/** Mês corrente ("AAAA-MM") no fuso informado. */
export function currentMonth(timeZone = "America/Sao_Paulo", now = new Date()): string {
  return todayIn(timeZone, now).slice(0, 7);
}

export function todayIn(timeZone = "America/Sao_Paulo", now = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone, year: "numeric", month: "2-digit", day: "2-digit" }).format(now);
}

export function addMonths(month: string, delta: number): string {
  const [y, m] = month.split("-").map(Number);
  const total = (y ?? 0) * 12 + ((m ?? 1) - 1) + delta;
  const ny = Math.floor(total / 12);
  const nm = (total % 12) + 1;
  return `${ny}-${String(nm).padStart(2, "0")}`;
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1).replace(".", ",")} MB`;
}

export const stateLabels: Record<InvoiceState, string> = {
  RASCUNHO: "Rascunho",
  PREVISTA: "Prevista",
  ABERTA: "Aberta",
  QUITADA_INFORMADA: "Pagamento informado",
  QUITADA_CONFIRMADA: "Confirmado pelo banco",
  CANCELADA: "Cancelada",
};

export const dueStatusLabels: Record<DueStatus, string> = {
  SEM_VENCIMENTO: "Sem vencimento",
  EM_DIA: "Em dia",
  VENCE_HOJE: "Vence hoje",
  ATRASADA: "Atrasada",
  NAO_APLICAVEL: "",
};

export const methodLabels: Record<PaymentMethod, string> = {
  PIX: "Pix",
  BOLETO: "Boleto",
  TRANSFERENCIA: "Transferência",
  DEBITO_AUTOMATICO: "Débito automático",
  CARTAO: "Cartão",
  DINHEIRO: "Dinheiro",
  OUTRO: "Outro",
};

export const sourceLabels: Record<string, string> = {
  MANUAL: "Manual",
  IMPORTACAO: "Importação",
  RECORRENCIA: "Recorrência",
  GMAIL: "Gmail",
  DDA: "DDA",
  API_FORNECEDOR: "API do fornecedor",
  OPEN_FINANCE: "Open Finance",
};

/** Motivo de uma importação descartada ou com falha. */
export const importErrorLabels: Record<string, string> = {
  DESCARTADA_PELO_USUARIO: "Descartada por você",
  CONTEUDO_INCOMPATIVEL: "O arquivo não corresponde ao tipo informado",
  PDF_INVALIDO: "PDF inválido ou corrompido",
  ARQUIVO_VAZIO: "Arquivo vazio",
  ARQUIVO_GRANDE_DEMAIS: "Arquivo acima do limite de tamanho",
  TIPO_NAO_SUPORTADO: "Tipo de arquivo não suportado",
  REMETENTE_NAO_AUTENTICADO: "Remetente não confirmado pelo Gmail (possível e-mail falso); anexo não baixado",
};

export const eventLabels: Record<string, string> = {
  CRIADA: "Fatura criada",
  ATUALIZADA: "Dados alterados",
  CONFIRMADA: "Fatura confirmada",
  CANCELADA: "Fatura cancelada",
  PAGAMENTO_INFORMADO: "Pagamento informado",
  REGISTRO_PAGAMENTO_CORRIGIDO: "Registro de pagamento corrigido",
  DOCUMENTO_ANEXADO: "Documento anexado",
  DOCUMENTO_REMOVIDO: "Documento removido",
  CODIGO_COPIADO: "Código de pagamento copiado",
  PREVISAO_GERADA: "Previsão gerada pela recorrência",
  IMPORTACAO_ASSOCIADA: "Importação associada",
  DUPLICIDADE_RECONHECIDA: "Duplicidade revisada e confirmada",
  DUPLICADA_COMO_RASCUNHO: "Duplicada como novo rascunho",
};

export const fieldLabels: Record<string, string> = {
  residenceId: "residência",
  supplierId: "fornecedor",
  categoryId: "categoria",
  description: "descrição",
  competence: "competência",
  issueDate: "emissão",
  dueDate: "vencimento",
  amount: "valor",
  externalDocumentNumber: "nº do documento",
  paymentLine: "linha digitável",
  pixPayload: "Pix copia e cola",
  notes: "observações",
};
