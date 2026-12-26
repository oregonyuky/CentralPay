"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useFilters } from "@/components/providers";
import { Alert, Button, Card, EmptyState, ErrorMessage, Loading, Modal, PageHeader, Pagination, SelectField, cx, errorText, useToast } from "@/components/ui";
import { ApiError, api, apiFetch, newIdempotencyKey } from "@/lib/api";
import { formatBytes, formatDate, formatDateTime, formatMoney, formatMonth, importErrorLabels, sourceLabels } from "@/lib/format";
import { invoiceRelatedKeys, useImportDetail, useImports, useResidences } from "@/lib/queries";
import type { ImportItem, ImportStatus, InvoiceDetail } from "@/lib/types";
import { DuplicateModal, duplicateCandidates } from "../invoices/duplicates";
import { ExtractionPanel } from "./extraction";
import { InvoiceForm, emptyInvoiceValues, toPayload, valuesFromInvoice, type InvoiceFormValues } from "../invoices/invoice-form";

const statusLabels: Record<ImportStatus, string> = {
  RECEBIDO: "Recebido",
  PROCESSANDO: "Processando",
  REVISAO: "Aguardando revisão",
  CONCLUIDO: "Concluído",
  DUPLICADO: "Duplicado",
  FALHA: "Descartado/falha",
};

/** Fila de importações: envio manual e Gmail (RF-029, RF-034, RF-039). */
export function ImportsPage() {
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const imports = useImports({ status: status || undefined, page, pageSize: 20 });
  const router = useRouter();
  const qc = useQueryClient();
  const toast = useToast();
  const fileRef = useRef<HTMLInputElement>(null);
  const [duplicate, setDuplicate] = useState<{ invoiceId?: string; importId?: string } | null>(null);
  const [dragging, setDragging] = useState(false);

  const upload = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append("file", file);
      return api<ImportItem>("/imports", { method: "POST", body: form });
    },
    onSuccess: (item) => {
      qc.invalidateQueries({ queryKey: ["imports"] });
      qc.invalidateQueries({ queryKey: ["invoices"] });
      router.push(`/app/importacoes/${item.id}`);
    },
    onError: (e) => {
      if (e instanceof ApiError && e.code === "DOCUMENTO_DUPLICADO") {
        setDuplicate((e.details ?? {}) as { invoiceId?: string; importId?: string });
      } else {
        toast(errorText(e), "danger");
      }
      if (fileRef.current) fileRef.current.value = "";
    },
  });

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Importações" description="Envie o PDF ou a foto de uma fatura. Um rascunho é criado e você preenche e confirma os dados — o envio sozinho não cria conta a pagar." />
      <Card>
        <div
          onDragOver={(e) => {
            e.preventDefault();
            setDragging(true);
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={(e) => {
            e.preventDefault();
            setDragging(false);
            const f = e.dataTransfer.files[0];
            if (f) upload.mutate(f);
          }}
          className={cx("flex flex-col items-center gap-3 rounded-xl border-2 border-dashed p-8 text-center", dragging ? "border-brand-500 bg-brand-50" : "border-line")}
        >
          <p className="font-medium">Arraste um arquivo aqui ou selecione</p>
          <p className="text-sm text-muted">PDF, JPG, JPEG ou PNG · até 10 MB · o conteúdo é validado e guardado em armazenamento privado</p>
          <label className="inline-flex cursor-pointer items-center gap-2 rounded-lg bg-brand-600 px-4 py-2.5 text-sm font-medium text-white hover:bg-brand-700">
            {upload.isPending ? "Enviando…" : "Selecionar arquivo"}
            <input
              ref={fileRef}
              type="file"
              className="sr-only"
              accept="application/pdf,image/png,image/jpeg,.pdf,.png,.jpg,.jpeg"
              disabled={upload.isPending}
              onChange={(e) => {
                const f = e.target.files?.[0];
                if (f) upload.mutate(f);
              }}
            />
          </label>
          <p className="text-xs text-muted">Vencimento, valor e código de pagamento são lidos do documento e sugeridos na revisão. Para receber faturas por e-mail, conecte o Gmail em{" "}
            <Link href="/app/integracoes" className="underline">
              Integrações
            </Link>
            .
          </p>
        </div>
      </Card>

      <div className="flex items-end justify-between gap-3">
        <h2 className="text-lg font-semibold">Fila</h2>
        <SelectField
          label="Status"
          className="w-56"
          value={status}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(1);
          }}
          options={Object.entries(statusLabels).map(([value, label]) => ({ value, label }))}
          placeholder="Todos"
        />
      </div>
      {imports.isPending ? (
        <Loading />
      ) : imports.isError ? (
        <ErrorMessage error={imports.error} onRetry={() => imports.refetch()} />
      ) : imports.data.items.length === 0 ? (
        <EmptyState title="Nenhuma importação" description="Os documentos enviados, e as faturas que chegam pelo Gmail, aparecem aqui até serem revisados." />
      ) : (
        <>
          <ul className="divide-y divide-line rounded-xl border border-line bg-white">
            {imports.data.items.map((i) => (
              <li key={i.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm">
                <span className="min-w-0">
                  <span className="block truncate font-medium">{i.document?.originalName ?? i.invoiceDescription ?? "Documento"}</span>
                  <span className="block text-xs text-muted">
                    {i.source === "GMAIL" ? (
                      <>
                        Gmail · <span className="break-all">{i.sender ?? "remetente"}</span>
                        {i.receivedAt && ` · recebido em ${formatDateTime(i.receivedAt)}`}
                      </>
                    ) : isProviderSource(i.source) ? (
                      <>
                        {sourceLabels[i.source]} · {i.sender ?? "beneficiário"}
                        {` · consultado em ${formatDateTime(i.createdAt)}`}
                      </>
                    ) : (
                      <>
                        Envio manual · {formatDateTime(i.createdAt)}
                      </>
                    )}
                    {i.document && ` · ${formatBytes(i.document.sizeBytes)}`}
                  </span>
                  {i.errorCode && (i.status === "FALHA" || i.status === "DUPLICADO") && (
                    <span className="block text-xs text-muted">{importErrorLabels[i.errorCode] ?? i.errorCode}</span>
                  )}
                </span>
                <span className="flex items-center gap-3">
                  <span className={cx("rounded-full px-2 py-0.5 text-xs font-semibold", i.status === "REVISAO" ? "bg-warn-50 text-warn" : i.status === "CONCLUIDO" ? "bg-brand-50 text-brand-700" : "bg-slate-100 text-slate-600")}>
                    {statusLabels[i.status]}
                  </span>
                  {i.status === "REVISAO" ? (
                    <Link href={`/app/importacoes/${i.id}`} className="font-medium text-brand-700 underline">
                      Revisar
                    </Link>
                  ) : i.invoiceId && i.status === "CONCLUIDO" ? (
                    <Link href={`/app/contas/${i.invoiceId}`} className="font-medium text-brand-700 underline">
                      Ver conta
                    </Link>
                  ) : null}
                </span>
              </li>
            ))}
          </ul>
          <Pagination page={imports.data.page} totalPages={imports.data.totalPages} onChange={setPage} />
        </>
      )}

      <Modal
        open={duplicate !== null}
        onClose={() => setDuplicate(null)}
        title="Documento já importado"
        footer={
          <>
            <Button variant="secondary" onClick={() => setDuplicate(null)}>
              Fechar
            </Button>
            {duplicate?.importId && (
              <Link href={`/app/importacoes/${duplicate.importId}`} className="rounded-lg bg-brand-600 px-4 py-2.5 text-sm font-medium text-white">
                Abrir importação
              </Link>
            )}
            {!duplicate?.importId && duplicate?.invoiceId && (
              <Link href={`/app/contas/${duplicate.invoiceId}`} className="rounded-lg bg-brand-600 px-4 py-2.5 text-sm font-medium text-white">
                Abrir conta
              </Link>
            )}
          </>
        }
      >
        <p className="text-sm">Este mesmo arquivo já foi enviado antes. Para evitar contas duplicadas, abra o registro existente.</p>
      </Modal>
    </div>
  );
}

/** Revisão lado a lado (UC-03, RN-15). */
export function ImportReviewPage({ id }: { id: string }) {
  const detail = useImportDetail(id);
  const { residenceId, month } = useFilters();
  const residences = useResidences();
  const router = useRouter();
  const qc = useQueryClient();
  const toast = useToast();
  const [forecastId, setForecastId] = useState("");
  const [error, setError] = useState<ApiError | null>(null);
  const [saving, setSaving] = useState(false);
  const [duplicates, setDuplicates] = useState<ReturnType<typeof duplicateCandidates>>(null);
  const [lastValues, setLastValues] = useState<InvoiceFormValues | null>(null);
  const [discarding, setDiscarding] = useState(false);
  // "Preencher manualmente" enquanto a leitura automática não termina.
  const [manual, setManual] = useState(false);

  async function confirm(values: InvoiceFormValues, acknowledgeDuplicates: boolean) {
    setSaving(true);
    setError(null);
    setLastValues(values);
    try {
      const result = await api<InvoiceDetail>(`/imports/${id}/confirm`, {
        method: "POST",
        body: { ...toPayload(values).payload, forecastInvoiceId: forecastId || null, acknowledgeDuplicates },
        idempotencyKey: newIdempotencyKey(),
      });
      invoiceRelatedKeys.forEach((k) => qc.invalidateQueries({ queryKey: k }));
      toast("Conta confirmada a partir do documento.");
      router.push(`/app/contas/${result.id}`);
    } catch (e) {
      const dup = duplicateCandidates(e);
      if (dup) setDuplicates(dup);
      else setError(e instanceof ApiError ? e : new ApiError(0, "ERRO", "Não foi possível confirmar."));
    } finally {
      setSaving(false);
    }
  }

  const discard = useMutation({
    mutationFn: () => api(`/imports/${id}/discard`, { method: "POST" }),
    onSuccess: () => {
      invoiceRelatedKeys.forEach((k) => qc.invalidateQueries({ queryKey: k }));
      toast("Importação descartada.");
      router.push("/app/importacoes");
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  const retry = useMutation({
    mutationFn: () => api(`/imports/${id}/retry`, { method: "POST" }),
    onSuccess: () => {
      setManual(false);
      qc.invalidateQueries({ queryKey: ["import", id] });
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  if (detail.isPending || residences.isPending) return <Loading />;
  if (detail.isError) return <ErrorMessage error={detail.error} onRetry={() => detail.refetch()} />;
  const d = detail.data;
  const fromProvider = isProviderSource(d.import.source);
  const reviewable = d.import.status === "REVISAO";
  const draft = d.draft;
  const defaults = draft
    ? { ...valuesFromInvoice(draft), residenceId: draft.residenceId ?? (residenceId || residences.data?.find((r) => r.isDefault)?.id || ""), competence: draft.competence ?? month }
    : emptyInvoiceValues({ competence: month });
  const extraction = d.import.extraction;
  const extracting = extraction?.status === "PENDENTE";
  const showForm = !extracting || manual;
  // Remonta o formulário quando a leitura termina, para que ele parta do rascunho já preenchido.
  // No modo manual a chave fica fixa: o que a pessoa digitou não é substituído sem ela pedir.
  const formKey = manual ? "manual" : (extraction?.completedAt ?? "sem-leitura");

  return (
    <div className="flex flex-col gap-5">
      <div>
        <Link href="/app/importacoes" className="text-sm font-medium text-brand-700 underline">
          ← Importações
        </Link>
        <PageHeader title={fromProvider ? "Revisar fatura" : "Revisar documento"} description={d.import.document?.originalName ?? d.import.sender ?? undefined} />
      </div>
      {d.import.source === "GMAIL" && (
        <Alert tone="info" title="Recebido pelo Gmail">
          Anexo de <span className="break-all font-medium">{d.import.sender ?? "remetente cadastrado"}</span>
          {d.import.receivedAt && <> em {formatDateTime(d.import.receivedAt)}</>}. Confira os dados com o documento: e-mails podem ser falsificados, e nada é pago automaticamente.
        </Alert>
      )}
      {fromProvider && (
        <Alert tone="info" title={`Consultado via ${sourceLabels[d.import.source]}`}>
          Fatura de <span className="font-medium">{d.import.sender ?? "beneficiário"}</span> informada pelo provedor que você conectou. Confira valor e beneficiário antes de
          confirmar: o CentralPay não paga nada automaticamente.
        </Alert>
      )}
      {!reviewable && (
        <Alert tone="info">
          Esta importação está com status &ldquo;{statusLabels[d.import.status]}&rdquo;.{" "}
          {d.import.invoiceId && d.import.status === "CONCLUIDO" && (
            <Link href={`/app/contas/${d.import.invoiceId}`} className="font-semibold underline">
              Ver conta
            </Link>
          )}
        </Alert>
      )}
      <div className="grid gap-5 lg:grid-cols-2">
        <Card className="lg:sticky lg:top-20 lg:h-fit">
          <h2 className="mb-3 text-lg font-semibold">Documento</h2>
          {d.import.document ? (
            <DocumentPreview documentId={d.import.document.id} mimeType={d.import.document.mimeType} name={d.import.document.originalName} />
          ) : (
            <p className="text-sm text-muted">{fromProvider ? "O provedor não enviou o PDF desta fatura. Os dados ao lado vieram dele." : "Documento indisponível."}</p>
          )}
        </Card>
        {reviewable && (
          <Card>
            <h2 className="mb-1 text-lg font-semibold">Dados da conta</h2>
            <p className="mb-4 text-sm text-muted">Confira valor, beneficiário e vencimento no documento. Nada é confirmado automaticamente.</p>
            <div className="mb-5 flex flex-col gap-3">
              <ExtractionPanel extraction={extraction} onRetry={() => retry.mutate()} retrying={retry.isPending} />
              {extracting && !manual && (
                <div>
                  <Button variant="secondary" onClick={() => setManual(true)}>
                    Preencher manualmente
                  </Button>
                </div>
              )}
              {manual && !extracting && extraction?.status === "CONCLUIDA" && extraction.fields.length > 0 && (
                <Alert tone="info">
                  <p>A leitura terminou depois que você começou a preencher.</p>
                  <div className="mt-2">
                    <Button variant="secondary" onClick={() => setManual(false)}>
                      Usar as sugestões (substitui o que foi digitado)
                    </Button>
                  </div>
                </Alert>
              )}
            </div>
            {showForm && d.forecasts.length > 0 && (
              <div className="mb-5">
                <SelectField
                  label="Corresponde a uma previsão?"
                  value={forecastId}
                  onChange={(e) => setForecastId(e.target.value)}
                  options={d.forecasts.map((f) => ({
                    value: f.id,
                    label: `${f.supplierName ?? f.description} · ${formatMonth(f.competence)} · vence ${formatDate(f.dueDate)}${f.amount ? ` · ${formatMoney(f.amount)}` : ""}`,
                  }))}
                  placeholder="Não — criar conta nova"
                  hint="Ao associar, a previsão é preenchida e confirmada, sem contar duas vezes."
                  error={error?.fieldError("forecastInvoiceId")}
                />
              </div>
            )}
            {showForm && (
              <InvoiceForm
                key={formKey}
                id="import-form"
                initial={defaults}
                error={error}
                existingCodes={draft ? { paymentLine: draft.paymentLineMasked, pix: draft.pixPayloadMasked } : undefined}
                onSubmit={(v) => confirm(v, false)}
              >
                <div className="flex flex-col-reverse gap-2 border-t border-line pt-4 sm:flex-row sm:justify-between">
                  <Button variant="ghost" onClick={() => setDiscarding(true)}>
                    Descartar importação
                  </Button>
                  <Button type="submit" loading={saving}>
                    Confirmar conta
                  </Button>
                </div>
              </InvoiceForm>
            )}
          </Card>
        )}
      </div>
      <DuplicateModal
        info={duplicates}
        confirming={saving}
        onCancel={() => setDuplicates(null)}
        onConfirmAnyway={() => {
          setDuplicates(null);
          if (lastValues) void confirm(lastValues, true);
        }}
      />
      <Modal
        open={discarding}
        onClose={() => setDiscarding(false)}
        title="Descartar importação?"
        footer={
          <>
            <Button variant="secondary" onClick={() => setDiscarding(false)}>
              Voltar
            </Button>
            <Button variant="danger" onClick={() => discard.mutate()} loading={discard.isPending}>
              Descartar
            </Button>
          </>
        }
      >
        <p className="text-sm">O rascunho e o arquivo enviado serão removidos.</p>
      </Modal>
    </div>
  );
}

/** Pré-visualização via Blob obtido de rota autenticada (sem URL pública). */
function DocumentPreview({ documentId, mimeType, name }: { documentId: string; mimeType: string; name: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let revoked = false;
    let objectUrl: string | null = null;
    apiFetch(`/documents/${documentId}/download`)
      .then((r) => r.blob())
      .then((blob) => {
        if (revoked) return;
        objectUrl = URL.createObjectURL(new Blob([blob], { type: mimeType }));
        setUrl(objectUrl);
      })
      .catch(() => setFailed(true));
    return () => {
      revoked = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [documentId, mimeType]);

  if (failed) return <Alert tone="danger">Não foi possível carregar a pré-visualização.</Alert>;
  if (!url) return <Loading label="Carregando documento…" />;
  if (mimeType.startsWith("image/")) {
    // eslint-disable-next-line @next/next/no-img-element -- blob local autenticado, sem otimização de imagem
    return <img src={url} alt={`Documento ${name}`} className="max-h-[70vh] w-full rounded-lg border border-line object-contain" />;
  }
  return (
    <object data={url} type="application/pdf" aria-label={`Documento ${name}`} className="h-[45vh] min-h-64 w-full rounded-lg border border-line lg:h-[70vh]">
      <p className="p-4 text-sm">
        Seu navegador não exibe PDFs embutidos.{" "}
        <a href={url} download={name} className="font-medium text-brand-700 underline">
          Baixar o documento
        </a>
      </p>
    </object>
  );
}

/** Importações que vieram de um provedor de faturas (DDA ou API de fornecedor), e não de um arquivo. */
function isProviderSource(source: string) {
  return source === "DDA" || source === "API_FORNECEDOR" || source === "OPEN_FINANCE";
}
