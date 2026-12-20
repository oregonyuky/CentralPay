"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useRef, useState, type ReactNode } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import {
  Alert,
  Button,
  Card,
  ErrorMessage,
  InputField,
  Loading,
  Modal,
  SelectField,
  StateBadge,
  TextAreaField,
  errorText,
  useToast,
} from "@/components/ui";
import { ApiError, api, apiFetch, downloadFile, newIdempotencyKey } from "@/lib/api";
import {
  dueStatusLabels,
  eventLabels,
  fieldLabels,
  formatBytes,
  formatDate,
  formatDateTime,
  formatMoney,
  formatMonth,
  formatMonthTitle,
  methodLabels,
  moneyToInput,
  parseMoneyInput,
  sourceLabels,
  todayIn,
} from "@/lib/format";
import { invoiceRelatedKeys, useInvoice, useInvoiceEvents, useMe, usePaymentOptions } from "@/lib/queries";
import type { CodeOption, InvoiceDetail, PaymentMethod, RevealedCode } from "@/lib/types";
import { DuplicateModal, duplicateCandidates } from "./duplicates";
import { InvoiceForm, toPayload, valuesFromInvoice, type InvoiceFormValues } from "./invoice-form";

function useInvalidateInvoice() {
  const qc = useQueryClient();
  return () => invoiceRelatedKeys.forEach((k) => qc.invalidateQueries({ queryKey: k }));
}

export function InvoiceDetailPage({ id }: { id: string }) {
  const invoice = useInvoice(id);
  if (invoice.isPending) return <Loading />;
  if (invoice.isError) {
    return (
      <div className="flex flex-col gap-4">
        <ErrorMessage error={invoice.error} onRetry={() => invoice.refetch()} />
        <Link href="/app/contas" className="text-sm font-medium text-brand-700 underline">
          Voltar para contas
        </Link>
      </div>
    );
  }
  return <InvoiceDetailView invoice={invoice.data} />;
}

function InvoiceDetailView({ invoice }: { invoice: InvoiceDetail }) {
  const [modal, setModal] = useState<"edit" | "cancel" | "pay" | "reverse" | null>(null);
  const [duplicates, setDuplicates] = useState<ReturnType<typeof duplicateCandidates>>(null);
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const router = useRouter();
  const i = invoice;
  const isDraft = i.state === "RASCUNHO" || i.state === "PREVISTA";
  const isOpen = i.state === "ABERTA";

  const confirm = useMutation({
    mutationFn: (acknowledgeDuplicates: boolean) =>
      api<InvoiceDetail>(`/invoices/${i.id}/confirm`, { method: "POST", body: { rowVersion: i.rowVersion, acknowledgeDuplicates }, idempotencyKey: newIdempotencyKey() }),
    onSuccess: () => {
      invalidate();
      setDuplicates(null);
      toast("Conta confirmada e incluída nos totais.");
    },
    onError: (e) => {
      const dup = duplicateCandidates(e);
      if (dup) setDuplicates(dup);
      else toast(errorText(e), "danger");
    },
  });

  const duplicate = useMutation({
    mutationFn: () => api<InvoiceDetail>(`/invoices/${i.id}/duplicate`, { method: "POST" }),
    onSuccess: (copy) => {
      invalidate();
      toast("Novo rascunho criado sem códigos nem comprovantes.");
      router.push(`/app/contas/${copy.id}`);
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  return (
    <div className="flex flex-col gap-5">
      <div>
        <Link href="/app/contas" className="text-sm font-medium text-brand-700 underline">
          ← Contas
        </Link>
        <div className="mt-2 flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
          <div>
            <h1 className="text-2xl font-semibold tracking-tight">{i.description || "Sem descrição"}</h1>
            <p className="mt-1 flex flex-wrap items-center gap-2 text-sm text-muted">
              <StateBadge state={i.state} dueStatus={i.dueStatus} />
              <span>{i.supplierName ?? "Fornecedor não definido"}</span>
              <span>·</span>
              <span>{formatMonthTitle(i.competence)}</span>
            </p>
          </div>
          <div className="text-left sm:text-right">
            <p className="tabular text-3xl font-semibold">{formatMoney(i.amount)}</p>
            <p className="text-sm text-muted">
              Vence em <span className="tabular font-medium text-ink">{formatDate(i.dueDate)}</span>
              {isOpen && i.dueStatus !== "EM_DIA" && i.dueStatus !== "NAO_APLICAVEL" && <span className="ml-1 font-semibold text-danger">({dueStatusLabels[i.dueStatus]})</span>}
            </p>
          </div>
        </div>
      </div>

      {i.state === "RASCUNHO" && <Alert tone="info">Rascunho: revise os dados e confirme para que esta conta entre nos totais.</Alert>}
      {i.state === "PREVISTA" && (
        <Alert tone="info">Previsão gerada pela recorrência. {i.amount ? "Confira o valor" : "Informe o valor da fatura real"} e confirme para incluí-la nos totais.</Alert>
      )}
      {i.state === "CANCELADA" && (
        <Alert tone="warn" title="Conta cancelada">
          Motivo: {i.cancellationReason}. Cancelada em {formatDateTime(i.cancelledAt)}.
        </Alert>
      )}

      <div className="flex flex-wrap gap-2">
        {isDraft && (
          <Button onClick={() => confirm.mutate(false)} loading={confirm.isPending}>
            Confirmar conta
          </Button>
        )}
        {i.state !== "CANCELADA" && (
          <Button variant="secondary" onClick={() => setModal("edit")}>
            Editar
          </Button>
        )}
        {(isDraft || isOpen) && (
          <Button variant="secondary" onClick={() => setModal("cancel")}>
            Cancelar conta
          </Button>
        )}
        {i.state !== "CANCELADA" && (
          <Button variant="ghost" onClick={() => duplicate.mutate()} loading={duplicate.isPending}>
            Duplicar como rascunho
          </Button>
        )}
      </div>

      <div className="grid gap-5 lg:grid-cols-3">
        <div className="flex flex-col gap-5 lg:col-span-2">
          {isOpen && <PaymentPanel invoice={i} onRegister={() => setModal("pay")} onEdit={() => setModal("edit")} />}
          {(i.state === "QUITADA_INFORMADA" || i.state === "QUITADA_CONFIRMADA") && i.activePayment && (
            <Card>
              <h2 className="mb-3 text-lg font-semibold">Pagamento</h2>
              <dl className="grid gap-3 text-sm sm:grid-cols-2">
                <Item label="Situação">
                  <span className="font-semibold text-brand-700">{i.activePayment.label}</span>
                  <span className="block text-xs text-muted">Declarado por você; não é confirmação bancária.</span>
                </Item>
                <Item label="Valor">{formatMoney(i.activePayment.amount)}</Item>
                <Item label="Pago em">{formatDate(i.activePayment.paidOn)}</Item>
                <Item label="Método">{methodLabels[i.activePayment.method]}</Item>
              </dl>
              {i.activePayment.origin === "MANUAL" && (
                <div className="mt-4">
                  <Button variant="secondary" onClick={() => setModal("reverse")}>
                    Corrigir registro de pagamento
                  </Button>
                </div>
              )}
            </Card>
          )}
          <DetailsCard invoice={i} />
          <DocumentsCard invoice={i} />
        </div>
        <HistoryCard invoice={i} />
      </div>

      {modal === "edit" && <EditInvoiceModal invoice={i} onClose={() => setModal(null)} />}
      {modal === "cancel" && <CancelModal invoice={i} onClose={() => setModal(null)} />}
      {modal === "pay" && <RegisterPaymentModal invoice={i} onClose={() => setModal(null)} />}
      {modal === "reverse" && i.activePayment && <ReversePaymentModal invoice={i} onClose={() => setModal(null)} />}
      <DuplicateModal info={duplicates} confirming={confirm.isPending} onCancel={() => setDuplicates(null)} onConfirmAnyway={() => confirm.mutate(true)} />
    </div>
  );
}

function Item({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-xs font-medium uppercase tracking-wide text-muted">{label}</dt>
      <dd className="mt-0.5 text-ink">{children}</dd>
    </div>
  );
}

function DetailsCard({ invoice: i }: { invoice: InvoiceDetail }) {
  return (
    <Card>
      <h2 className="mb-3 text-lg font-semibold">Dados da conta</h2>
      <dl className="grid gap-4 text-sm sm:grid-cols-2 lg:grid-cols-3">
        <Item label="Residência">{i.residenceName ?? "—"}</Item>
        <Item label="Fornecedor">{i.supplierName ?? "—"}</Item>
        <Item label="Categoria">{i.categoryName ?? "—"}</Item>
        <Item label="Valor original">{formatMoney(i.amount)}</Item>
        <Item label="Competência">
          <span>{formatMonthTitle(i.competence)}</span>
        </Item>
        <Item label="Vencimento">{formatDate(i.dueDate)}</Item>
        <Item label="Emissão">{formatDate(i.issueDate)}</Item>
        <Item label="Nº do documento">{i.externalDocumentNumber ?? "—"}</Item>
        <Item label="Origem">{sourceLabels[i.source] ?? i.source}</Item>
        <Item label="Linha digitável">{i.paymentLineMasked ? <span className="font-mono text-xs">{i.paymentLineMasked}</span> : "—"}</Item>
        <Item label="Pix copia e cola">{i.pixPayloadMasked ? <span className="font-mono text-xs">{i.pixPayloadMasked}</span> : "—"}</Item>
        <Item label="Atualizada em">{formatDateTime(i.updatedAt)}</Item>
        {i.notes && (
          <div className="sm:col-span-2 lg:col-span-3">
            <Item label="Observações">
              <span className="whitespace-pre-wrap">{i.notes}</span>
            </Item>
          </div>
        )}
      </dl>
    </Card>
  );
}

// ---------- Pagamento (RF-043..046) ----------

function PaymentPanel({ invoice, onRegister, onEdit }: { invoice: InvoiceDetail; onRegister: () => void; onEdit: () => void }) {
  const options = usePaymentOptions(invoice.id);
  const [copying, setCopying] = useState<"BOLETO" | "PIX" | null>(null);
  const [leaving, setLeaving] = useState(false);

  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">Pagar esta conta</h2>
      <p className="mb-4 text-sm text-muted">A CentralPay não realiza pagamentos. Use o aplicativo do seu banco e depois registre aqui o pagamento.</p>
      {options.isPending ? (
        <Loading />
      ) : options.isError ? (
        <ErrorMessage error={options.error} onRetry={() => options.refetch()} />
      ) : (
        <div className="flex flex-col gap-3">
          <CodeRow title="Linha digitável" option={options.data.paymentLine} onCopy={() => setCopying("BOLETO")} onFix={onEdit} />
          <CodeRow title="Pix copia e cola" option={options.data.pix} onCopy={() => setCopying("PIX")} onFix={onEdit} />
          {options.data.officialWebsite && (
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-line p-3 text-sm">
              <span>
                <span className="font-medium">Site oficial cadastrado</span>
                <span className="block break-all text-xs text-muted">{options.data.officialWebsite}</span>
              </span>
              <Button variant="secondary" size="sm" onClick={() => setLeaving(true)}>
                Abrir site
              </Button>
            </div>
          )}
          {!options.data.paymentLine.available && !options.data.pix.available && !options.data.officialWebsite && (
            <p className="text-sm text-muted">Sem código de pagamento cadastrado. Você ainda pode registrar um pagamento feito por transferência, débito ou dinheiro.</p>
          )}
          <div className="flex flex-wrap items-center gap-3 border-t border-line pt-3">
            <Button onClick={onRegister}>Registrar pagamento</Button>
            <span className="text-xs text-muted">Ficará marcado como &ldquo;Pagamento informado&rdquo;.</span>
          </div>
        </div>
      )}
      {copying && options.data && <CopyCodeModal invoiceId={invoice.id} kind={copying} expected={options.data.expectedAmount} supplier={options.data.supplierName} warnings={options.data.warnings} onClose={() => setCopying(null)} />}
      <Modal
        open={leaving}
        onClose={() => setLeaving(false)}
        title="Você está saindo da CentralPay"
        footer={
          <>
            <Button variant="secondary" onClick={() => setLeaving(false)}>
              Voltar
            </Button>
            <a
              href={options.data?.officialWebsite ?? "#"}
              target="_blank"
              rel="noopener noreferrer"
              onClick={() => setLeaving(false)}
              className="inline-flex items-center justify-center rounded-lg bg-brand-600 px-4 py-2.5 text-sm font-medium text-white hover:bg-brand-700"
            >
              Continuar para o site externo
            </a>
          </>
        }
      >
        <p className="text-sm">
          Você será levado para <strong className="break-all">{options.data?.officialWebsite}</strong>, endereço cadastrado por você. Confirme que é o site oficial do fornecedor antes de informar dados.
        </p>
      </Modal>
    </Card>
  );
}

function CodeRow({ title, option, onCopy, onFix }: { title: string; option: CodeOption; onCopy: () => void; onFix: () => void }) {
  if (!option.available) return null;
  return (
    <div className="flex flex-col gap-2 rounded-lg border border-line p-3 text-sm sm:flex-row sm:items-center sm:justify-between">
      <span className="min-w-0">
        <span className="font-medium">{title}</span>
        <span className="block font-mono text-xs text-muted">{option.masked}</span>
        {option.valid ? (
          <span className="block text-xs text-brand-700">
            Estrutura válida{option.kind === "ARRECADACAO" ? " (conta de consumo/arrecadação)" : option.kind === "BOLETO_BANCARIO" ? " (boleto bancário)" : ""}
            {option.embeddedAmount && ` · valor no código ${formatMoney(option.embeddedAmount)}`}
            {option.amountMatches === false && <strong className="text-danger"> · difere do valor da conta</strong>}
            {option.declaredPayeeName && ` · recebedor declarado no código: ${option.declaredPayeeName} (não verificado)`}
          </span>
        ) : (
          <span className="block text-xs font-medium text-danger">Código inválido: {option.errorMessage}</span>
        )}
      </span>
      {option.valid ? (
        <Button variant="secondary" size="sm" onClick={onCopy}>
          Copiar código
        </Button>
      ) : (
        <Button variant="secondary" size="sm" onClick={onFix}>
          Corrigir
        </Button>
      )}
    </div>
  );
}

function CopyCodeModal({
  invoiceId,
  kind,
  expected,
  supplier,
  warnings,
  onClose,
}: {
  invoiceId: string;
  kind: "BOLETO" | "PIX";
  expected: string | null;
  supplier: string | null;
  warnings: string[];
  onClose: () => void;
}) {
  const toast = useToast();
  const [copied, setCopied] = useState<string | null>(null);
  const reveal = useMutation({
    mutationFn: () => api<RevealedCode>(`/invoices/${invoiceId}/payment-code/reveal`, { method: "POST", body: { kind } }),
    onSuccess: async (data) => {
      try {
        await navigator.clipboard.writeText(data.code);
        toast("Código copiado. Cole no aplicativo do seu banco e confira os dados.");
        onClose();
      } catch {
        // Sem permissão de área de transferência: mostra para cópia manual.
        setCopied(data.code);
      }
    },
  });
  return (
    <Modal
      open
      onClose={onClose}
      title="Antes de copiar o código"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          {!copied && (
            <Button onClick={() => reveal.mutate()} loading={reveal.isPending}>
              Entendi, copiar código
            </Button>
          )}
        </>
      }
    >
      <div className="flex flex-col gap-3 text-sm">
        <dl className="grid grid-cols-2 gap-3 rounded-lg bg-canvas p-3">
          <Item label="Valor esperado">
            <span className="tabular text-lg font-semibold">{formatMoney(expected)}</span>
          </Item>
          <Item label="Fornecedor esperado">{supplier ?? "—"}</Item>
        </dl>
        {warnings.map((w) => (
          <Alert key={w} tone="warn">
            {w}
          </Alert>
        ))}
        {reveal.isError && <Alert tone="danger">{errorText(reveal.error)}</Alert>}
        {copied && (
          <InputField label="Copie manualmente" value={copied} readOnly onFocus={(e) => e.currentTarget.select()} hint="Seu navegador não permitiu copiar automaticamente." />
        )}
      </div>
    </Modal>
  );
}

const methods: PaymentMethod[] = ["PIX", "BOLETO", "TRANSFERENCIA", "DEBITO_AUTOMATICO", "CARTAO", "DINHEIRO", "OUTRO"];

function RegisterPaymentModal({ invoice, onClose }: { invoice: InvoiceDetail; onClose: () => void }) {
  const me = useMe();
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const [amount, setAmount] = useState(moneyToInput(invoice.amount));
  const [paidOn, setPaidOn] = useState(todayIn(me.data?.timeZone));
  const [method, setMethod] = useState<string>(invoice.pixPayloadMasked ? "PIX" : invoice.paymentLineMasked ? "BOLETO" : "");
  const [evidence, setEvidence] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);
  const key = useRef(newIdempotencyKey());

  const save = useMutation({
    mutationFn: (canonical: string) =>
      api(`/invoices/${invoice.id}/payments/manual`, {
        method: "POST",
        body: { amount: canonical, paidOn, method, evidenceDocumentId: evidence || null },
        idempotencyKey: key.current,
      }),
    onSuccess: () => {
      invalidate();
      toast("Pagamento informado registrado.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;

  function submit() {
    const canonical = parseMoneyInput(amount);
    if (!canonical) {
      setLocalError("Valor inválido.");
      return;
    }
    setLocalError(null);
    save.mutate(canonical);
  }

  return (
    <Modal
      open
      onClose={onClose}
      title="Registrar pagamento informado"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button onClick={submit} loading={save.isPending}>
            Registrar
          </Button>
        </>
      }
    >
      <form
        className="flex flex-col gap-4"
        onSubmit={(e) => {
          e.preventDefault();
          submit();
        }}
      >
        <Alert tone="info">Registre somente depois de pagar pelo seu banco. Este registro é uma declaração sua e não movimenta dinheiro.</Alert>
        {err && Object.keys(err.fieldErrors).length === 0 && <Alert tone="danger">{err.message}</Alert>}
        <InputField
          label="Valor pago (R$)"
          inputMode="decimal"
          value={amount}
          onChange={(e) => setAmount(e.target.value)}
          error={localError ?? err?.fieldError("amount")}
          hint={`Deve ser igual ao valor da conta (${formatMoney(invoice.amount)}). Se houve juros ou desconto, edite a conta com o motivo antes.`}
          required
        />
        <InputField label="Data do pagamento" type="date" value={paidOn} max={todayIn(me.data?.timeZone)} onChange={(e) => setPaidOn(e.target.value)} error={err?.fieldError("paidOn")} required />
        <SelectField
          label="Método"
          value={method}
          onChange={(e) => setMethod(e.target.value)}
          options={methods.map((m) => ({ value: m, label: methodLabels[m] }))}
          placeholder="Selecione"
          error={err?.fieldError("method")}
          required
        />
        <SelectField
          label="Comprovante (opcional)"
          value={evidence}
          onChange={(e) => setEvidence(e.target.value)}
          options={invoice.documents.map((d) => ({ value: d.id, label: `${d.originalName}${d.purpose === "RECEIPT" ? " (comprovante)" : ""}` }))}
          placeholder={invoice.documents.length ? "Nenhum" : "Anexe o comprovante em Documentos"}
          error={err?.fieldError("evidenceDocumentId")}
        />
      </form>
    </Modal>
  );
}

function ReversePaymentModal({ invoice, onClose }: { invoice: InvoiceDetail; onClose: () => void }) {
  const [reason, setReason] = useState("");
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const key = useRef(newIdempotencyKey());
  const save = useMutation({
    mutationFn: () => api(`/invoices/${invoice.id}/payments/${invoice.activePayment!.id}/reverse-record`, { method: "POST", body: { reason }, idempotencyKey: key.current }),
    onSuccess: () => {
      invalidate();
      toast("Registro corrigido. A conta voltou a ficar em aberto.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Modal
      open
      onClose={onClose}
      title="Corrigir registro de pagamento"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Voltar
          </Button>
          <Button variant="danger" onClick={() => save.mutate()} loading={save.isPending}>
            Corrigir registro
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4 text-sm">
        <Alert tone="warn">Isto apenas corrige o registro na CentralPay e reabre a conta. Não estorna nem cancela nenhuma transação bancária.</Alert>
        {err && !err.fieldError("reason") && <Alert tone="danger">{err.message}</Alert>}
        <TextAreaField label="Motivo da correção" value={reason} onChange={(e) => setReason(e.target.value)} error={err?.fieldError("reason")} required maxLength={500} />
      </div>
    </Modal>
  );
}

// ---------- Edição e cancelamento ----------

function EditInvoiceModal({ invoice, onClose }: { invoice: InvoiceDetail; onClose: () => void }) {
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const [reason, setReason] = useState("");
  const save = useMutation({
    mutationFn: (values: InvoiceFormValues) =>
      api<InvoiceDetail>(`/invoices/${invoice.id}`, {
        method: "PATCH",
        body: { ...toPayload(values).payload, rowVersion: invoice.rowVersion, reason: reason.trim() || null },
      }),
    onSuccess: () => {
      invalidate();
      toast("Alterações salvas.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  const settled = invoice.state === "QUITADA_INFORMADA" || invoice.state === "QUITADA_CONFIRMADA";
  return (
    <Modal
      open
      onClose={onClose}
      title="Editar conta"
      size="lg"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" form="edit-invoice" loading={save.isPending}>
            Salvar alterações
          </Button>
        </>
      }
    >
      {settled && (
        <div className="mb-4">
          <Alert tone="warn">Conta quitada: somente descrição e observações podem mudar. Para alterar valores, corrija antes o registro de pagamento.</Alert>
        </div>
      )}
      {err?.code === "CONFLITO_CONCORRENCIA" && (
        <div className="mb-4">
          <Alert tone="danger">Esta conta foi alterada em outra sessão. Feche e recarregue a página para ver a versão atual.</Alert>
        </div>
      )}
      <InvoiceForm
        id="edit-invoice"
        initial={valuesFromInvoice(invoice)}
        error={err?.code === "CONFLITO_CONCORRENCIA" ? null : err}
        onSubmit={(v) => save.mutate(v)}
        existingCodes={{ paymentLine: invoice.paymentLineMasked, pix: invoice.pixPayloadMasked }}
        currentLinks={{ residenceId: invoice.residenceId, supplierId: invoice.supplierId, categoryId: invoice.categoryId }}
      >
        {invoice.state === "ABERTA" && (
          <TextAreaField
            label="Motivo da alteração"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            error={err?.fieldError("reason")}
            hint="Obrigatório se o valor mudar (ex.: juros, desconto, fatura reemitida)."
            maxLength={500}
          />
        )}
      </InvoiceForm>
    </Modal>
  );
}

function CancelModal({ invoice, onClose }: { invoice: InvoiceDetail; onClose: () => void }) {
  const [reason, setReason] = useState("");
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const save = useMutation({
    mutationFn: () => api(`/invoices/${invoice.id}/cancel`, { method: "POST", body: { reason, rowVersion: invoice.rowVersion } }),
    onSuccess: () => {
      invalidate();
      toast("Conta cancelada e removida dos totais. O histórico foi mantido.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Modal
      open
      onClose={onClose}
      title="Cancelar conta?"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Voltar
          </Button>
          <Button variant="danger" onClick={() => save.mutate()} loading={save.isPending}>
            Cancelar conta
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4 text-sm">
        <p>A conta deixa de compor os totais. Cancelamento é definitivo; para recuperar, duplique como novo rascunho.</p>
        {err && !err.fieldError("reason") && <Alert tone="danger">{err.message}</Alert>}
        <TextAreaField label="Motivo" value={reason} onChange={(e) => setReason(e.target.value)} error={err?.fieldError("reason")} required maxLength={500} />
      </div>
    </Modal>
  );
}

// ---------- Documentos (RF-028/030) ----------

function DocumentsCard({ invoice }: { invoice: InvoiceDetail }) {
  const invalidate = useInvalidateInvoice();
  const toast = useToast();
  const [purpose, setPurpose] = useState<"INVOICE" | "RECEIPT">("INVOICE");
  const [removing, setRemoving] = useState<string | null>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  const upload = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append("file", file);
      form.append("purpose", purpose);
      return api(`/invoices/${invoice.id}/documents`, { method: "POST", body: form });
    },
    onSuccess: () => {
      invalidate();
      toast("Documento anexado.");
      if (fileRef.current) fileRef.current.value = "";
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  const remove = useMutation({
    mutationFn: (id: string) => apiFetch(`/documents/${id}`, { method: "DELETE" }),
    onSuccess: () => {
      invalidate();
      setRemoving(null);
      toast("Documento removido.");
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  return (
    <Card>
      <h2 className="mb-3 text-lg font-semibold">Documentos</h2>
      {invoice.documents.length === 0 ? (
        <p className="text-sm text-muted">Nenhum documento anexado.</p>
      ) : (
        <ul className="divide-y divide-line rounded-lg border border-line">
          {invoice.documents.map((d) => (
            <li key={d.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm">
              <span className="min-w-0">
                <span className="block truncate font-medium">{d.originalName}</span>
                <span className="text-xs text-muted">
                  {d.purpose === "RECEIPT" ? "Comprovante" : "Fatura"} · {formatBytes(d.sizeBytes)} · {formatDateTime(d.createdAt)} · {d.origin === "IMPORTACAO_MANUAL" ? "Importação" : "Anexo manual"}
                </span>
              </span>
              <span className="flex gap-2">
                <Button variant="secondary" size="sm" onClick={() => downloadFile(`/documents/${d.id}/download`, d.originalName).catch((e) => toast(errorText(e), "danger"))}>
                  Baixar
                </Button>
                {invoice.state !== "CANCELADA" && (
                  <Button variant="ghost" size="sm" onClick={() => setRemoving(d.id)}>
                    Remover
                  </Button>
                )}
              </span>
            </li>
          ))}
        </ul>
      )}
      {invoice.state !== "CANCELADA" && (
        <div className="mt-4 flex flex-col gap-3 sm:flex-row sm:items-end">
          <SelectField
            label="Tipo"
            value={purpose}
            onChange={(e) => setPurpose(e.target.value as "INVOICE" | "RECEIPT")}
            options={[
              { value: "INVOICE", label: "Fatura" },
              { value: "RECEIPT", label: "Comprovante de pagamento" },
            ]}
            className="sm:w-56"
          />
          <label className="inline-flex cursor-pointer items-center justify-center gap-2 rounded-lg border border-line bg-white px-4 py-2.5 text-sm font-medium hover:bg-brand-50 focus-within:outline focus-within:outline-3 focus-within:outline-brand-500">
            {upload.isPending ? "Enviando…" : "Anexar arquivo (PDF, JPG ou PNG, até 10 MB)"}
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
        </div>
      )}
      <Modal
        open={removing !== null}
        onClose={() => setRemoving(null)}
        title="Remover documento?"
        footer={
          <>
            <Button variant="secondary" onClick={() => setRemoving(null)}>
              Voltar
            </Button>
            <Button variant="danger" loading={remove.isPending} onClick={() => removing && remove.mutate(removing)}>
              Remover
            </Button>
          </>
        }
      >
        <p className="text-sm">O arquivo será excluído do armazenamento. A remoção fica registrada no histórico da conta.</p>
      </Modal>
    </Card>
  );
}

// ---------- Histórico (RF-018, RF-070) ----------

function describeMetadata(raw: string): string | null {
  try {
    const m = JSON.parse(raw) as Record<string, unknown>;
    const parts: string[] = [];
    if (Array.isArray(m.fields)) parts.push(`Campos: ${(m.fields as string[]).map((f) => fieldLabels[f] ?? f).join(", ")}`);
    if (typeof m.previousAmount === "string" || typeof m.newAmount === "string") parts.push(`Valor: ${formatMoney(m.previousAmount as string)} → ${formatMoney(m.newAmount as string)}`);
    if (typeof m.amount === "string" && !m.fields) parts.push(`Valor: ${formatMoney(m.amount)}`);
    if (typeof m.paidOn === "string") parts.push(`Pago em ${formatDate(m.paidOn)}`);
    if (typeof m.method === "string") parts.push(methodLabels[m.method as PaymentMethod] ?? m.method);
    if (typeof m.kind === "string") parts.push(m.kind === "PIX_COPIA_E_COLA" ? "Pix" : "Linha digitável");
    if (typeof m.competence === "string") parts.push(`Competência ${formatMonth(m.competence)}`);
    if (typeof m.source === "string") parts.push(`Origem: ${sourceLabels[m.source] ?? m.source}`);
    return parts.length ? parts.join(" · ") : null;
  } catch {
    return null;
  }
}

function HistoryCard({ invoice }: { invoice: InvoiceDetail }) {
  const events = useInvoiceEvents(invoice.id);
  return (
    <Card className="h-fit">
      <h2 className="mb-3 text-lg font-semibold">Histórico</h2>
      {events.isPending ? (
        <Loading />
      ) : events.isError ? (
        <ErrorMessage error={events.error} onRetry={() => events.refetch()} />
      ) : events.data.length === 0 ? (
        <p className="text-sm text-muted">Sem eventos.</p>
      ) : (
        <ol className="relative flex flex-col gap-4 border-l border-line pl-4">
          {[...events.data].reverse().map((e) => {
            const meta = describeMetadata(e.metadata);
            return (
              <li key={e.id} className="text-sm">
                <span className="absolute -left-1.5 mt-1.5 h-3 w-3 rounded-full border-2 border-white bg-brand-500" aria-hidden="true" />
                <p className="font-medium">{eventLabels[e.eventType] ?? e.eventType}</p>
                <p className="text-xs text-muted">
                  {formatDateTime(e.occurredAt)} · {e.actorType === "USUARIO" ? "Você" : e.actorType === "WORKER" ? "Automação" : "Sistema"}
                </p>
                {meta && <p className="mt-0.5 text-xs text-ink">{meta}</p>}
                {e.reason && <p className="mt-0.5 text-xs italic text-ink">Motivo: {e.reason}</p>}
              </li>
            );
          })}
        </ol>
      )}
    </Card>
  );
}
