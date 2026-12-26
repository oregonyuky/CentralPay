"use client";

import { Alert, Button } from "@/components/ui";
import { formatDate, formatMoney, formatMonth } from "@/lib/format";
import type { ExtractedField, ExtractionSnapshot, ExtractionStatus } from "@/lib/types";

const fieldLabels: Record<string, string> = {
  dueDate: "Vencimento",
  amount: "Valor",
  competence: "Competência",
  paymentLine: "Linha digitável",
  pixPayload: "Pix copia e cola",
  externalDocumentNumber: "Nº do documento",
  issuerCnpj: "CNPJ do emissor",
};

const sourceLabels: Record<ExtractedField["source"], string> = {
  TEXTO: "texto do PDF",
  CODIGO: "código de pagamento",
  OCR: "OCR",
  PROVEDOR: "dados do provedor",
};

/** Motivo legível para quando a leitura não trouxe nada (RF-035). */
export const extractionFailureText: Record<Exclude<ExtractionStatus, "PENDENTE" | "CONCLUIDA">, string> = {
  SEM_TEXTO: "O arquivo não tem texto legível (provavelmente é uma imagem escaneada) e o OCR não está ativo.",
  PROTEGIDO: "O PDF está protegido por senha.",
  ILEGIVEL: "O arquivo parece corrompido ou num formato que não conseguimos ler.",
  LIMITE_PAGINAS: "O documento tem páginas demais para a leitura automática.",
  TEMPO_ESGOTADO: "A leitura demorou mais que o limite.",
  INDISPONIVEL: "O arquivo não está disponível para leitura.",
};

export function formatExtractedValue(field: ExtractedField): string {
  switch (field.name) {
    case "dueDate":
      return formatDate(field.value);
    case "amount":
      return formatMoney(field.value);
    case "competence":
      return formatMonth(field.value);
    default:
      return field.value;
  }
}

/** Painel com o que a leitura automática encontrou. Os valores já estão no formulário; aqui só se mostra a origem. */
export function ExtractionPanel({
  extraction,
  onRetry,
  retrying,
}: {
  extraction: ExtractionSnapshot | null | undefined;
  onRetry?: () => void;
  retrying?: boolean;
}) {
  if (!extraction) return null;
  const fromProvider = extraction.fields.length > 0 && extraction.fields.every((f) => f.source === "PROVEDOR");
  const retry = onRetry && !fromProvider && (
    <Button variant="secondary" onClick={onRetry} loading={retrying}>
      Ler o documento de novo
    </Button>
  );

  if (extraction.status === "PENDENTE") {
    return (
      <Alert tone="info" title="Lendo o documento…">
        Os campos encontrados serão sugeridos no formulário em instantes.
      </Alert>
    );
  }

  if (extraction.status !== "CONCLUIDA") {
    return (
      <Alert tone="warn" title="Não foi possível ler o documento automaticamente">
        <p>{extractionFailureText[extraction.status]} Preencha os dados conferindo o documento ao lado.</p>
        {retry && <div className="mt-3">{retry}</div>}
      </Alert>
    );
  }

  if (extraction.fields.length === 0) {
    return (
      <Alert tone="info" title="Nenhum campo reconhecido">
        <p>O documento foi lido, mas não encontramos vencimento, valor nem código de pagamento. Preencha manualmente.</p>
        {retry && <div className="mt-3">{retry}</div>}
      </Alert>
    );
  }

  return (
    <section aria-labelledby="extraction-title" className="@container rounded-lg border border-line bg-slate-50 p-3 text-sm">
      <h3 id="extraction-title" className="font-semibold">
        {fromProvider ? "Dados informados pelo provedor" : <>Sugestões lidas do documento{extraction.usedOcr ? " (via OCR)" : ""}</>}
      </h3>
      <p className="mb-2 text-xs text-muted">Já preenchidas no formulário quando o campo estava vazio. Confira cada uma antes de confirmar.</p>
      <dl className="grid grid-cols-1 gap-y-2 @md:grid-cols-[auto_1fr] @md:gap-x-3 @md:gap-y-1.5">
        {extraction.fields.map((f) => (
          <div key={f.name} className="contents">
            <dt className="text-xs text-muted @md:text-sm">{fieldLabels[f.name] ?? f.name}</dt>
            <dd className="flex flex-wrap items-center gap-2">
              <span className="font-medium tabular-nums">{formatExtractedValue(f)}</span>
              <span
                className={f.confidence === "ALTA" ? "rounded-full bg-brand-50 px-2 py-0.5 text-xs text-brand-700" : "rounded-full bg-warn-50 px-2 py-0.5 text-xs text-warn"}
              >
                {f.confidence === "ALTA" ? "confiança alta" : "conferir"}
              </span>
              <span className="text-xs text-muted">
                {sourceLabels[f.source]}
                {f.page ? ` · pág. ${f.page}` : ""}
              </span>
            </dd>
          </div>
        ))}
      </dl>
      {retry && <div className="mt-3">{retry}</div>}
    </section>
  );
}
