"use client";

import { useState, type FormEvent, type ReactNode } from "react";
import { Alert, InputField, SelectField, TextAreaField } from "@/components/ui";
import type { ApiError } from "@/lib/api";
import { fieldLabels, moneyToInput, parseMoneyInput } from "@/lib/format";
import { useCategories, useResidences, useSuppliers } from "@/lib/queries";
import type { InvoiceDetail } from "@/lib/types";

export interface InvoiceFormValues {
  residenceId: string;
  supplierId: string;
  categoryId: string;
  description: string;
  competence: string;
  issueDate: string;
  dueDate: string;
  amount: string;
  externalDocumentNumber: string;
  paymentLine: string;
  pixPayload: string;
  notes: string;
  clearPaymentLine: boolean;
  clearPixPayload: boolean;
}

/** Corpo da API (InvoiceInput) a partir do formulário. Valor convertido para string canônica. */
export interface InvoicePayload {
  residenceId: string | null;
  supplierId: string | null;
  categoryId: string | null;
  description: string | null;
  competence: string | null;
  issueDate: string | null;
  dueDate: string | null;
  amount: string | null;
  externalDocumentNumber: string | null;
  paymentLine: string | null;
  pixPayload: string | null;
  notes: string | null;
  clearPaymentLine: boolean;
  clearPixPayload: boolean;
}

export function emptyInvoiceValues(defaults: Partial<InvoiceFormValues> = {}): InvoiceFormValues {
  return {
    residenceId: "",
    supplierId: "",
    categoryId: "",
    description: "",
    competence: "",
    issueDate: "",
    dueDate: "",
    amount: "",
    externalDocumentNumber: "",
    paymentLine: "",
    pixPayload: "",
    notes: "",
    clearPaymentLine: false,
    clearPixPayload: false,
    ...defaults,
  };
}

/** Valores de formulário a partir de um detalhe. Códigos não são reenviados (ficam mascarados no servidor). */
export function valuesFromInvoice(i: InvoiceDetail): InvoiceFormValues {
  return {
    residenceId: i.residenceId ?? "",
    supplierId: i.supplierId ?? "",
    categoryId: i.categoryId ?? "",
    description: i.description,
    competence: i.competence ?? "",
    issueDate: i.issueDate ?? "",
    dueDate: i.dueDate ?? "",
    amount: moneyToInput(i.amount),
    externalDocumentNumber: i.externalDocumentNumber ?? "",
    paymentLine: "",
    pixPayload: "",
    notes: i.notes ?? "",
    clearPaymentLine: false,
    clearPixPayload: false,
  };
}

const orNull = (v: string) => (v.trim() === "" ? null : v.trim());

export function toPayload(v: InvoiceFormValues): { payload: InvoicePayload; amountError?: string } {
  let amount: string | null = null;
  let amountError: string | undefined;
  if (v.amount.trim() !== "") {
    amount = parseMoneyInput(v.amount);
    if (amount === null) amountError = "Valor inválido. Use, por exemplo, 1.680,40.";
  }
  return {
    payload: {
      residenceId: orNull(v.residenceId),
      supplierId: orNull(v.supplierId),
      categoryId: orNull(v.categoryId),
      description: orNull(v.description),
      competence: orNull(v.competence),
      issueDate: orNull(v.issueDate),
      dueDate: orNull(v.dueDate),
      amount,
      externalDocumentNumber: orNull(v.externalDocumentNumber),
      paymentLine: orNull(v.paymentLine),
      pixPayload: orNull(v.pixPayload),
      notes: orNull(v.notes),
      clearPaymentLine: v.clearPaymentLine,
      clearPixPayload: v.clearPixPayload,
    },
    amountError,
  };
}

interface Props {
  id: string;
  initial: InvoiceFormValues;
  error?: ApiError | null;
  onSubmit: (values: InvoiceFormValues, submitter: string | null) => void;
  /** Quando editando, mostra que códigos existentes permanecem se os campos ficarem vazios. */
  existingCodes?: { paymentLine: string | null; pix: string | null };
  /** Ids já vinculados (permitidos mesmo se arquivados, RN-16). */
  currentLinks?: { residenceId?: string | null; supplierId?: string | null; categoryId?: string | null };
  children?: ReactNode;
}

export function InvoiceForm({ id, initial, error, onSubmit, existingCodes, currentLinks, children }: Props) {
  const [v, setV] = useState(initial);
  const [localErrors, setLocalErrors] = useState<Record<string, string>>({});
  const residences = useResidences(true);
  const suppliers = useSuppliers(true);
  const categories = useCategories(true);

  const set = <K extends keyof InvoiceFormValues>(key: K, value: InvoiceFormValues[K]) => setV((prev) => ({ ...prev, [key]: value }));

  function onSupplierChange(supplierId: string) {
    const supplier = suppliers.data?.find((s) => s.id === supplierId);
    setV((prev) => ({
      ...prev,
      supplierId,
      categoryId: prev.categoryId || supplier?.categoryId || "",
      description: prev.description || (supplier ? supplier.name : ""),
    }));
  }

  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const { amountError } = toPayload(v);
    setLocalErrors(amountError ? { amount: amountError } : {});
    if (amountError) return;
    const submitter = (e.nativeEvent as SubmitEvent).submitter?.getAttribute("value") ?? null;
    onSubmit(v, submitter);
  }

  const fe = (field: string) => localErrors[field] ?? error?.fieldError(field);
  const opts = <T extends { id: string; name: string; isArchived: boolean }>(items: T[] | undefined, current?: string | null) =>
    (items ?? []).filter((x) => !x.isArchived || x.id === current).map((x) => ({ value: x.id, label: x.isArchived ? `${x.name} (arquivado)` : x.name }));

  const generalErrors = error && error.code === "VALIDACAO" ? Object.entries(error.fieldErrors) : [];

  return (
    <form id={id} onSubmit={submit} className="@container flex flex-col gap-5" noValidate>
      {error && error.code !== "VALIDACAO" && Object.keys(error.fieldErrors).length === 0 && <Alert tone="danger">{error.message}</Alert>}
      {generalErrors.length > 0 && (
        <Alert tone="danger" title="Revise os campos">
          <ul className="list-inside list-disc">
            {generalErrors.map(([field, messages]) => (
              <li key={field}>
                {fieldLabels[field] ? `${fieldLabels[field]}: ` : ""}
                {messages[0]}
              </li>
            ))}
          </ul>
        </Alert>
      )}

      <fieldset className="grid gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-semibold text-muted">Vínculos</legend>
        <SelectField
          label="Residência"
          value={v.residenceId}
          onChange={(e) => set("residenceId", e.target.value)}
          options={opts(residences.data, currentLinks?.residenceId)}
          placeholder="Selecione"
          error={fe("residenceId")}
          required
        />
        <SelectField
          label="Fornecedor"
          value={v.supplierId}
          onChange={(e) => onSupplierChange(e.target.value)}
          options={opts(suppliers.data, currentLinks?.supplierId)}
          placeholder="Selecione"
          error={fe("supplierId")}
          hint={suppliers.data?.length === 0 ? "Cadastre um fornecedor em Fornecedores." : undefined}
          required
        />
        <SelectField
          label="Categoria"
          value={v.categoryId}
          onChange={(e) => set("categoryId", e.target.value)}
          options={opts(categories.data, currentLinks?.categoryId)}
          placeholder="Selecione"
          error={fe("categoryId")}
          required
        />
        <InputField label="Descrição" value={v.description} onChange={(e) => set("description", e.target.value)} error={fe("description")} maxLength={200} required />
      </fieldset>

      <fieldset className="grid gap-4 @sm:grid-cols-2 @2xl:grid-cols-4">
        <legend className="mb-2 text-sm font-semibold text-muted">Valores e datas</legend>
        <InputField
          label="Valor (R$)"
          inputMode="decimal"
          value={v.amount}
          onChange={(e) => set("amount", e.target.value)}
          error={fe("amount")}
          placeholder="0,00"
          hint="Ex.: 1.680,40"
          required
        />
        <InputField label="Competência" type="month" value={v.competence} onChange={(e) => set("competence", e.target.value)} error={fe("competence")} hint="Mês a que a despesa pertence." required />
        <InputField label="Vencimento" type="date" value={v.dueDate} onChange={(e) => set("dueDate", e.target.value)} error={fe("dueDate")} required />
        <InputField label="Emissão (opcional)" type="date" value={v.issueDate} onChange={(e) => set("issueDate", e.target.value)} error={fe("issueDate")} />
      </fieldset>

      <fieldset className="grid gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-semibold text-muted">Dados de cobrança (opcionais)</legend>
        <InputField
          label="Linha digitável"
          inputMode="numeric"
          autoComplete="off"
          value={v.paymentLine}
          onChange={(e) => set("paymentLine", e.target.value)}
          error={fe("paymentLine")}
          hint={existingCodes?.paymentLine ? `Atual: ${existingCodes.paymentLine}. Deixe vazio para manter ou informe uma nova.` : "Boleto (47 dígitos) ou conta de consumo (48 dígitos). Validamos os dígitos verificadores."}
        />
        <InputField
          label="Pix copia e cola"
          autoComplete="off"
          value={v.pixPayload}
          onChange={(e) => set("pixPayload", e.target.value)}
          error={fe("pixPayload")}
          hint={existingCodes?.pix ? `Atual: ${existingCodes.pix}. Deixe vazio para manter ou informe um novo.` : "Validamos estrutura e CRC; não verificamos o recebedor."}
        />
        {(existingCodes?.paymentLine || existingCodes?.pix) && (
          <div className="flex flex-col gap-2 text-sm sm:col-span-2">
            {existingCodes.paymentLine && (
              <label className="flex items-center gap-2">
                <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={v.clearPaymentLine} onChange={(e) => set("clearPaymentLine", e.target.checked)} />
                Remover a linha digitável atual
              </label>
            )}
            {existingCodes.pix && (
              <label className="flex items-center gap-2">
                <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={v.clearPixPayload} onChange={(e) => set("clearPixPayload", e.target.checked)} />
                Remover o Pix copia e cola atual
              </label>
            )}
          </div>
        )}
        <InputField label="Nº do documento (opcional)" value={v.externalDocumentNumber} onChange={(e) => set("externalDocumentNumber", e.target.value)} error={fe("externalDocumentNumber")} maxLength={60} />
        <TextAreaField label="Observações" value={v.notes} onChange={(e) => set("notes", e.target.value)} error={fe("notes")} maxLength={1000} />
      </fieldset>
      {children}
    </form>
  );
}
