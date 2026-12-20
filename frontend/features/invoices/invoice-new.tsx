"use client";

import { useRouter } from "next/navigation";
import { useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useFilters } from "@/components/providers";
import { Alert, Button, ButtonLink, Card, PageHeader, useToast } from "@/components/ui";
import { ApiError, api, newIdempotencyKey } from "@/lib/api";
import { invoiceRelatedKeys, useResidences, useSuppliers } from "@/lib/queries";
import type { InvoiceDetail } from "@/lib/types";
import { DuplicateModal, duplicateCandidates } from "./duplicates";
import { InvoiceForm, emptyInvoiceValues, toPayload, type InvoiceFormValues } from "./invoice-form";

/** UC-02: nova conta. Cria rascunho e, se solicitado, confirma (RN-04) tratando duplicidades. */
export function NewInvoicePage() {
  const router = useRouter();
  const qc = useQueryClient();
  const toast = useToast();
  const { month, residenceId } = useFilters();
  const residences = useResidences();
  const suppliers = useSuppliers();
  const [error, setError] = useState<ApiError | null>(null);
  const [saving, setSaving] = useState(false);
  const [draftId, setDraftId] = useState<string | null>(null);
  const [duplicates, setDuplicates] = useState<ReturnType<typeof duplicateCandidates>>(null);
  // Chave estável por tentativa: reenvio do mesmo formulário não cria duas faturas.
  const createKey = useRef(newIdempotencyKey());

  const defaultResidence = residenceId || residences.data?.find((r) => r.isDefault)?.id || "";

  async function confirm(id: string, acknowledgeDuplicates: boolean) {
    try {
      await api<InvoiceDetail>(`/invoices/${id}/confirm`, { method: "POST", body: { acknowledgeDuplicates }, idempotencyKey: newIdempotencyKey() });
      invoiceRelatedKeys.forEach((k) => qc.invalidateQueries({ queryKey: k }));
      toast("Conta confirmada e incluída nos totais.");
      router.push(`/app/contas/${id}`);
    } catch (e) {
      const dup = duplicateCandidates(e);
      if (dup) {
        setDuplicates(dup);
        return;
      }
      setError(e instanceof ApiError ? e : null);
      toast(e instanceof ApiError ? e.message : "Não foi possível confirmar.", "danger");
      router.push(`/app/contas/${id}`);
    }
  }

  async function submit(values: InvoiceFormValues, submitter: string | null) {
    setSaving(true);
    setError(null);
    try {
      let id = draftId;
      if (!id) {
        const created = await api<InvoiceDetail>("/invoices", { method: "POST", body: toPayload(values).payload, idempotencyKey: createKey.current });
        id = created.id;
        setDraftId(id);
      }
      if (submitter === "confirm") {
        await confirm(id, false);
      } else {
        invoiceRelatedKeys.forEach((k) => qc.invalidateQueries({ queryKey: k }));
        toast("Rascunho salvo. Ele não entra nos totais até ser confirmado.");
        router.push(`/app/contas/${id}`);
      }
    } catch (e) {
      setError(e instanceof ApiError ? e : new ApiError(0, "ERRO", "Não foi possível salvar."));
    } finally {
      setSaving(false);
    }
  }

  const missingSetup = residences.data?.length === 0 || suppliers.data?.length === 0;

  return (
    <div>
      <PageHeader title="Nova conta" description="Preencha, revise e confirme. Rascunhos não entram nos totais." />
      {missingSetup && (
        <div className="mb-4">
          <Alert tone="warn" title="Cadastro inicial pendente">
            Para registrar contas, cadastre ao menos uma residência e um fornecedor.
            <span className="mt-2 flex flex-wrap gap-2">
              {residences.data?.length === 0 && <ButtonLink href="/app/residencias" variant="secondary">Cadastrar residência</ButtonLink>}
              {suppliers.data?.length === 0 && <ButtonLink href="/app/fornecedores" variant="secondary">Cadastrar fornecedor</ButtonLink>}
            </span>
          </Alert>
        </div>
      )}
      {draftId && (
        <div className="mb-4">
          <Alert tone="info">Rascunho já criado. Ao salvar novamente você será levado ao rascunho para revisá-lo.</Alert>
        </div>
      )}
      <Card>
        {residences.isPending ? null : (
          <InvoiceForm id="new-invoice" initial={emptyInvoiceValues({ residenceId: defaultResidence, competence: month })} error={error} onSubmit={submit}>
            <div className="flex flex-col-reverse gap-2 border-t border-line pt-4 sm:flex-row sm:justify-end">
              <Button variant="secondary" type="submit" value="draft" loading={saving}>
                Salvar rascunho
              </Button>
              <Button type="submit" value="confirm" loading={saving}>
                Salvar e confirmar
              </Button>
            </div>
          </InvoiceForm>
        )}
      </Card>
      <DuplicateModal
        info={duplicates}
        onCancel={() => {
          setDuplicates(null);
          if (draftId) router.push(`/app/contas/${draftId}`);
        }}
        onConfirmAnyway={() => {
          setDuplicates(null);
          if (draftId) void confirm(draftId, true);
        }}
      />
    </div>
  );
}
