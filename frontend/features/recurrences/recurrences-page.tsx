"use client";

import Link from "next/link";
import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useFilters } from "@/components/providers";
import { Alert, Button, Card, EmptyState, ErrorMessage, InputField, Loading, Modal, PageHeader, SelectField, errorText, useToast } from "@/components/ui";
import { ApiError, api } from "@/lib/api";
import { formatMoney, formatMonth, formatMonthTitle, moneyToInput, parseMoneyInput } from "@/lib/format";
import { useCategories, useRecurrences, useResidences, useSuppliers } from "@/lib/queries";
import type { Recurrence } from "@/lib/types";

/** Recorrências mensais (RF-022..025). */
export function RecurrencesPage() {
  const recurrences = useRecurrences();
  const [editing, setEditing] = useState<Recurrence | "new" | null>(null);
  const qc = useQueryClient();
  const toast = useToast();
  const toggle = useMutation({
    mutationFn: (r: Recurrence) => api(`/recurrences/${r.id}/${r.active ? "pause" : "resume"}`, { method: "POST" }),
    onSuccess: (_, r) => {
      ["recurrences", "invoices", "dashboard", "calendar"].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
      toast(r.active ? "Recorrência pausada. As contas já geradas foram mantidas." : "Recorrência retomada.");
    },
    onError: (e) => toast(errorText(e), "danger"),
  });

  return (
    <div>
      <PageHeader
        title="Recorrências"
        description="Modelos mensais geram uma previsão por competência. Previsões só entram nos totais após revisão e confirmação."
        actions={<Button onClick={() => setEditing("new")}>Nova recorrência</Button>}
      />
      {recurrences.isPending ? (
        <Loading />
      ) : recurrences.isError ? (
        <ErrorMessage error={recurrences.error} onRetry={() => recurrences.refetch()} />
      ) : recurrences.data.length === 0 ? (
        <EmptyState title="Nenhuma recorrência" description="Crie, por exemplo, o aluguel (valor fixo) ou a conta de energia (valor variável)." action={<Button onClick={() => setEditing("new")}>Criar recorrência</Button>} />
      ) : (
        <ul className="grid gap-3 *:min-w-0 md:grid-cols-2">
          {recurrences.data.map((r) => (
            <li key={r.id}>
              <Card as="article">
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <h2 className="truncate font-semibold">{r.description}</h2>
                    <p className="text-sm text-muted">
                      {r.supplierName} · {r.residenceName}
                    </p>
                  </div>
                  <span className={`rounded-full px-2 py-0.5 text-xs font-semibold ${r.active ? "bg-brand-50 text-brand-700" : "bg-slate-100 text-slate-600"}`}>{r.active ? "Ativa" : "Pausada"}</span>
                </div>
                <dl className="mt-3 grid grid-cols-2 gap-2 text-sm">
                  <div>
                    <dt className="text-xs text-muted">Vencimento</dt>
                    <dd>Todo dia {r.nominalDueDay}</dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted">Valor</dt>
                    <dd>{r.amountType === "FIXO" ? formatMoney(r.fixedAmount) : "Variável"}</dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted">Período</dt>
                    <dd>
                      {formatMonthTitle(r.startMonth)}
                      {r.endMonth ? ` a ${formatMonth(r.endMonth)}` : " em diante"}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs text-muted">Geradas</dt>
                    <dd>
                      <Link href={`/app/contas?supplierId=${r.supplierId}&view=todas&todos=1`} className="underline">
                        {r.generatedCount} conta(s)
                      </Link>
                    </dd>
                  </div>
                </dl>
                <div className="mt-4 flex flex-wrap gap-2">
                  <Button variant="secondary" size="sm" onClick={() => setEditing(r)}>
                    Editar modelo
                  </Button>
                  <Button variant="ghost" size="sm" onClick={() => toggle.mutate(r)} loading={toggle.isPending && toggle.variables?.id === r.id}>
                    {r.active ? "Pausar" : "Retomar"}
                  </Button>
                </div>
              </Card>
            </li>
          ))}
        </ul>
      )}
      {editing && <RecurrenceModal recurrence={editing === "new" ? null : editing} onClose={() => setEditing(null)} />}
    </div>
  );
}

function RecurrenceModal({ recurrence, onClose }: { recurrence: Recurrence | null; onClose: () => void }) {
  const { month, residenceId } = useFilters();
  const residences = useResidences(true);
  const suppliers = useSuppliers(true);
  const categories = useCategories(true);
  const qc = useQueryClient();
  const toast = useToast();
  const [form, setForm] = useState({
    residenceId: recurrence?.residenceId ?? (residenceId || residences.data?.find((r) => r.isDefault)?.id || ""),
    supplierId: recurrence?.supplierId ?? "",
    categoryId: recurrence?.categoryId ?? "",
    description: recurrence?.description ?? "",
    nominalDueDay: String(recurrence?.nominalDueDay ?? 10),
    amountType: recurrence?.amountType ?? "VARIAVEL",
    fixedAmount: moneyToInput(recurrence?.fixedAmount),
    startMonth: recurrence?.startMonth ?? month,
    endMonth: recurrence?.endMonth ?? "",
  });
  const [localError, setLocalError] = useState<string | null>(null);
  const set = (k: keyof typeof form, v: string) => setForm((f) => ({ ...f, [k]: v }));

  const save = useMutation({
    mutationFn: (fixedAmount: string | null) => {
      const body = {
        residenceId: form.residenceId || null,
        supplierId: form.supplierId || null,
        categoryId: form.categoryId || null,
        description: form.description,
        nominalDueDay: Number(form.nominalDueDay),
        amountType: form.amountType,
        fixedAmount,
        startMonth: form.startMonth,
        endMonth: form.endMonth || null,
      };
      return recurrence ? api(`/recurrences/${recurrence.id}`, { method: "PATCH", body }) : api("/recurrences", { method: "POST", body });
    },
    onSuccess: () => {
      ["recurrences", "invoices", "dashboard", "calendar"].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
      toast(recurrence ? "Modelo atualizado. Somente gerações futuras serão afetadas." : "Recorrência criada. A previsão do mês corrente foi gerada, se aplicável.");
      onClose();
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  const active = <T extends { id: string; name: string; isArchived: boolean }>(items: T[] | undefined, current?: string) =>
    (items ?? []).filter((x) => !x.isArchived || x.id === current).map((x) => ({ value: x.id, label: x.name }));

  function submit() {
    let fixed: string | null = null;
    if (form.amountType === "FIXO") {
      fixed = parseMoneyInput(form.fixedAmount);
      if (!fixed) {
        setLocalError("Informe um valor válido.");
        return;
      }
    }
    setLocalError(null);
    save.mutate(fixed);
  }

  return (
    <Modal
      open
      onClose={onClose}
      size="lg"
      title={recurrence ? "Editar recorrência" : "Nova recorrência"}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button onClick={submit} loading={save.isPending}>
            Salvar
          </Button>
        </>
      }
    >
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          submit();
        }}
      >
        {recurrence && (
          <div className="sm:col-span-2">
            <Alert tone="info">Alterações afetam somente as próximas gerações. Contas já geradas não mudam.</Alert>
          </div>
        )}
        {err && Object.keys(err.fieldErrors).length === 0 && (
          <div className="sm:col-span-2">
            <Alert tone="danger">{err.message}</Alert>
          </div>
        )}
        <SelectField label="Residência" value={form.residenceId} onChange={(e) => set("residenceId", e.target.value)} options={active(residences.data, recurrence?.residenceId)} placeholder="Selecione" error={err?.fieldError("residenceId")} required />
        <SelectField
          label="Fornecedor"
          value={form.supplierId}
          onChange={(e) => {
            const s = suppliers.data?.find((x) => x.id === e.target.value);
            setForm((f) => ({ ...f, supplierId: e.target.value, categoryId: f.categoryId || s?.categoryId || "", description: f.description || s?.name || "" }));
          }}
          options={active(suppliers.data, recurrence?.supplierId)}
          placeholder="Selecione"
          error={err?.fieldError("supplierId")}
          required
        />
        <SelectField label="Categoria" value={form.categoryId} onChange={(e) => set("categoryId", e.target.value)} options={active(categories.data, recurrence?.categoryId)} placeholder="Selecione" error={err?.fieldError("categoryId")} required />
        <InputField label="Descrição" value={form.description} onChange={(e) => set("description", e.target.value)} error={err?.fieldError("description")} required maxLength={200} />
        <InputField
          label="Dia de vencimento"
          type="number"
          min={1}
          max={31}
          value={form.nominalDueDay}
          onChange={(e) => set("nominalDueDay", e.target.value)}
          error={err?.fieldError("nominalDueDay")}
          hint="Em meses mais curtos, usamos o último dia do mês."
          required
        />
        <SelectField
          label="Tipo de valor"
          value={form.amountType}
          onChange={(e) => set("amountType", e.target.value)}
          options={[
            { value: "VARIAVEL", label: "Variável (preencher a cada mês)" },
            { value: "FIXO", label: "Fixo" },
          ]}
          error={err?.fieldError("amountType")}
        />
        {form.amountType === "FIXO" && (
          <InputField label="Valor fixo (R$)" inputMode="decimal" value={form.fixedAmount} onChange={(e) => set("fixedAmount", e.target.value)} error={localError ?? err?.fieldError("fixedAmount")} required />
        )}
        <InputField label="Competência inicial" type="month" value={form.startMonth} onChange={(e) => set("startMonth", e.target.value)} error={err?.fieldError("startMonth")} disabled={recurrence !== null} required />
        <InputField label="Competência final (opcional)" type="month" value={form.endMonth} onChange={(e) => set("endMonth", e.target.value)} error={err?.fieldError("endMonth")} />
      </form>
    </Modal>
  );
}
