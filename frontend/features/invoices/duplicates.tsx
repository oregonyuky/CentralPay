"use client";

import Link from "next/link";
import { Alert, Button, Modal } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { formatDate, formatMoney, formatMonth, stateLabels } from "@/lib/format";
import type { DuplicateCandidate } from "@/lib/types";

export function duplicateCandidates(error: unknown): { kind: "EXATA" | "SEMELHANTE"; candidates: DuplicateCandidate[] } | null {
  if (!(error instanceof ApiError)) return null;
  if (error.code !== "POSSIVEL_DUPLICIDADE" && error.code !== "DUPLICIDADE_EXATA") return null;
  return {
    kind: error.code === "DUPLICIDADE_EXATA" ? "EXATA" : "SEMELHANTE",
    candidates: Array.isArray(error.details) ? (error.details as DuplicateCandidate[]) : [],
  };
}

/** Aviso de duplicidade (RF-026, RN-13): exata bloqueia; semelhante permite confirmar após revisão. */
export function DuplicateModal({
  info,
  onCancel,
  onConfirmAnyway,
  confirming,
}: {
  info: { kind: "EXATA" | "SEMELHANTE"; candidates: DuplicateCandidate[] } | null;
  onCancel: () => void;
  onConfirmAnyway: () => void;
  confirming?: boolean;
}) {
  const exact = info?.kind === "EXATA";
  return (
    <Modal
      open={info !== null}
      onClose={onCancel}
      title={exact ? "Fatura já registrada" : "Possível duplicidade"}
      size="lg"
      footer={
        <>
          <Button variant="secondary" onClick={onCancel}>
            {exact ? "Fechar" : "Manter como rascunho"}
          </Button>
          {!exact && (
            <Button onClick={onConfirmAnyway} loading={confirming}>
              É uma cobrança distinta — confirmar
            </Button>
          )}
        </>
      }
    >
      <div className="flex flex-col gap-3 text-sm">
        {exact ? (
          <Alert tone="danger">Já existe uma fatura efetiva com o mesmo código de pagamento ou número de documento deste fornecedor. A confirmação foi bloqueada.</Alert>
        ) : (
          <Alert tone="warn">Encontramos faturas parecidas. Nada foi apagado ou mesclado: revise antes de confirmar.</Alert>
        )}
        <ul className="divide-y divide-line rounded-lg border border-line">
          {info?.candidates.map((c) => (
            <li key={c.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2">
              <span>
                <span className="font-medium">{c.description}</span>
                <span className="block text-xs text-muted">
                  {formatMonth(c.competence)} · vence {formatDate(c.dueDate)} · {stateLabels[c.state]} · {c.matchKind === "EXATA" ? "mesmo código/documento" : "dados semelhantes"}
                </span>
              </span>
              <span className="flex items-center gap-3">
                <span className="tabular font-semibold">{formatMoney(c.amount)}</span>
                <Link href={`/app/contas/${c.id}`} className="text-brand-700 underline" target="_blank">
                  Abrir
                </Link>
              </span>
            </li>
          ))}
        </ul>
      </div>
    </Modal>
  );
}
