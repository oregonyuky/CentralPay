"use client";

import Link from "next/link";
import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import {
  Alert,
  Button,
  Card,
  Modal,
  SelectField,
  cx,
  errorText,
  useToast,
} from "@/components/ui";
import { api } from "@/lib/api";
import { formatDate, formatDateTime } from "@/lib/format";
import { keys, useProviders } from "@/lib/queries";
import type {
  IntegrationStatus,
  InvoiceProvider,
  ProviderCapability,
} from "@/lib/types";

const statusText: Record<IntegrationStatus, { label: string; tone: string }> = {
  NAO_CONECTADA: {
    label: "Não conectado",
    tone: "bg-slate-100 text-slate-600",
  },
  DESCONECTADA: { label: "Desconectado", tone: "bg-slate-100 text-slate-600" },
  ATIVA: { label: "Conectado", tone: "bg-brand-50 text-brand-700" },
  REQUER_RECONEXAO: {
    label: "Reconexão necessária",
    tone: "bg-warn-50 text-warn",
  },
};

export const capabilityLabels: Record<ProviderCapability, string> = {
  BOLETOS_REGISTRADOS: "Boletos registrados no seu CPF",
  FATURAS_DE_CONSUMO: "Faturas de consumo do fornecedor",
  CODIGO_DE_PAGAMENTO: "Linha digitável",
  DOCUMENTO_PDF: "PDF da fatura, quando houver",
  SITUACAO_DE_PAGAMENTO: "Ignora o que já foi pago ou cancelado",
  FATURAS_DE_CARTAO: "Faturas dos cartões de crédito",
  PAGAMENTOS_REALIZADOS: "Avisa quando uma conta em aberto aparece paga no extrato",
};

const syncErrors: Record<string, string> = {
  AUTORIZACAO_REVOGADA: "O acesso foi revogado ou expirou no provedor.",
  CREDENCIAL_INVALIDA:
    "O provedor recusou as chaves configuradas no servidor (no Pluggy, o secret vale 180 dias). Gere novas chaves, atualize o .env, reinicie e conecte de novo.",
  PLUGGY_NAO_CONFIGURADO: "O acesso do Pluggy não está completo no servidor. Confira o .env (README, seção Open Finance).",
  PROVEDOR_INDISPONIVEL:
    "O provedor não respondeu na última tentativa; o sistema tenta de novo sozinho.",
};

/**
 * Itens de lista (`<li>`) para a grade de Integrações.
 * Provedores de faturas (fase 3): DDA e APIs de fornecedores. Lista o que esta instalação tem contratado;
 * sem nenhum, mostra o cartão como indisponível.
 */
export function ProvidersSection() {
  // Depois de "Consultar agora": acompanha até o worker registrar a nova consulta.
  const [waiting, setWaiting] = useState<Record<string, string | null>>({});
  const running = (p: InvoiceProvider) =>
    p.key in waiting &&
    p.connection?.status === "ATIVA" &&
    (p.connection.lastSyncAt ?? null) === waiting[p.key] &&
    !p.connection.lastErrorCode;
  const providers = useProviders({
    pollWhile: (list) => (list ?? []).some(running),
  });

  if (providers.isPending) {
    return (
      <li>
        <Card as="article">
          <h2 className="font-semibold">DDA e APIs de fornecedores</h2>
          <p className="mt-2 text-sm text-muted">Carregando…</p>
        </Card>
      </li>
    );
  }
  if (providers.isError) {
    return (
      <li>
        <Card as="article">
          <h2 className="font-semibold">DDA e APIs de fornecedores</h2>
          <Alert tone="danger">{errorText(providers.error)}</Alert>
        </Card>
      </li>
    );
  }
  if (providers.data.length === 0) {
    return (
      <li>
        <Card as="article" className="h-full">
          <div className="flex items-start justify-between gap-2">
            <h2 className="font-semibold">DDA e APIs de fornecedores</h2>
            <span className="shrink-0 rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold text-slate-600">
              Indisponível · Fase 3
            </span>
          </div>
          <p className="mt-2 text-sm text-muted">
            Consulta de boletos registrados e faturas, quando contratualmente
            disponível. Nenhum banco ou fornecedor está contratado nesta
            instalação.
          </p>
        </Card>
      </li>
    );
  }
  return (
    <>
      {providers.data.map((p) => (
        <li key={p.key} className="md:col-span-2">
          <ProviderCard
            provider={p}
            polling={running(p)}
            onSyncStarted={(lastSyncAt) => {
              setWaiting((w) => ({ ...w, [p.key]: lastSyncAt }));
              window.setTimeout(
                () =>
                  setWaiting((w) => {
                    const rest = { ...w };
                    delete rest[p.key];
                    return rest;
                  }),
                90_000,
              );
            }}
          />
        </li>
      ))}
    </>
  );
}

function ProviderCard({
  provider: p,
  polling,
  onSyncStarted,
}: {
  provider: InvoiceProvider;
  polling: boolean;
  onSyncStarted: (lastSyncAt: string | null) => void;
}) {
  const qc = useQueryClient();
  const toast = useToast();
  const [consent, setConsent] = useState(false);
  const [disconnectOpen, setDisconnectOpen] = useState(false);
  const [discard, setDiscard] = useState(false);
  const c = p.connection;
  const status = statusText[c?.status ?? "NAO_CONECTADA"];
  const connected = c?.status === "ATIVA";
  const base = `/integrations/providers/${encodeURIComponent(p.key)}`;
  const kindLabel = p.kind === "DDA" ? "DDA" : p.kind === "OPEN_FINANCE" ? "Open Finance" : "API do fornecedor";

  function refresh(data: InvoiceProvider) {
    qc.setQueryData<InvoiceProvider[]>(keys.providers, (list) =>
      list?.map((x) => (x.key === data.key ? data : x)),
    );
    qc.invalidateQueries({ queryKey: ["imports"] });
  }

  const connect = useMutation({
    mutationFn: () =>
      api<InvoiceProvider>(`${base}/connect`, {
        method: "POST",
        body: { consent },
      }),
    onSuccess: (data) => {
      refresh(data);
      setConsent(false);
      onSyncStarted(data.connection?.lastSyncAt ?? null);
      toast(
        `${p.name} conectado. Os boletos em aberto aparecem em Importações para revisão.`,
      );
    },
  });
  const sync = useMutation({
    mutationFn: (full: boolean) =>
      api<InvoiceProvider>(`${base}/sync${full ? "?full=true" : ""}`, {
        method: "POST",
      }),
    onSuccess: (data) => {
      refresh(data);
      onSyncStarted(data.connection?.lastSyncAt ?? null);
      toast(
        "Consulta iniciada. As faturas novas aparecem em Importações para revisão.",
      );
    },
  });
  const patch = useMutation({
    mutationFn: (body: { syncEnabled?: boolean; initialDays?: number }) =>
      api<InvoiceProvider>(base, { method: "PATCH", body }),
    onSuccess: refresh,
  });
  const disconnect = useMutation({
    mutationFn: () =>
      api<InvoiceProvider>(`${base}/disconnect`, {
        method: "POST",
        body: { discardPendingImports: discard },
      }),
    onSuccess: (data) => {
      refresh(data);
      setDisconnectOpen(false);
      toast(p.revokesRemotely ? `${p.name} desconectado e acesso revogado.` : `${p.name} desconectado. Revogue também no Pluggy Passport, se quiser encerrar o acesso lá.`);
    },
  });

  return (
    <Card as="article" className="@container flex flex-col gap-4">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h2 className="font-semibold">{p.name}</h2>
          <p className="text-sm text-muted">
            {kindLabel} · faturas em aberto entram na fila de revisão. Só
            consulta: o CentralPay não paga nem altera cobranças.
          </p>
        </div>
        <span
          className={cx(
            "shrink-0 rounded-full px-2 py-0.5 text-xs font-semibold",
            status.tone,
          )}
        >
          {status.label}
        </span>
      </div>

      {p.isSimulated && (
        <Alert tone="info" title="Provedor simulado">
          Os boletos deste provedor são fictícios (banco 999), para testar o
          fluxo. Nenhum dado sai para bancos ou fornecedores. Não pague esses
          boletos.
        </Alert>
      )}

      {c?.status === "REQUER_RECONEXAO" && (
        <Alert tone="warn" title="Reconecte para continuar recebendo faturas">
          {syncErrors[c.lastErrorCode ?? ""] ??
            "O acesso ao provedor não está mais válido."}
        </Alert>
      )}

      <div className="grid gap-3 text-sm @lg:grid-cols-2">
        <div className="min-w-0">
          <p className="font-medium">O que este provedor traz</p>
          <ul className="mt-1 list-disc pl-5 text-muted">
            {p.capabilities.map((cap) => (
              <li key={cap}>{capabilityLabels[cap] ?? cap}</li>
            ))}
          </ul>
        </div>
        <div className="min-w-0">
          <p className="font-medium">Cobertura</p>
          <p className="mt-1 text-muted">{p.coverage}</p>
        </div>
      </div>

      {!connected ? (
        <div className="flex flex-col gap-3">
          <label className="flex items-start gap-2 rounded-lg border border-line bg-canvas p-3 text-sm">
            <input
              type="checkbox"
              className="mt-0.5 h-4 w-4 shrink-0 accent-brand-600"
              checked={consent}
              onChange={(e) => setConsent(e.target.checked)}
            />
            <span>{p.consentText}</span>
          </label>
          <div>
            <Button
              onClick={() => connect.mutate()}
              loading={connect.isPending}
              disabled={!consent}
            >
              {c?.status === "REQUER_RECONEXAO"
                ? `Reconectar ${p.name}`
                : `Conectar ${p.name}`}
            </Button>
            {!consent && (
              <p className="mt-2 text-xs text-muted">
                Marque o consentimento acima para conectar.
              </p>
            )}
            {connect.isError && (
              <p className="mt-2 text-sm text-danger" role="alert">
                {errorText(connect.error)}
              </p>
            )}
          </div>
        </div>
      ) : (
        <>
          <dl className="grid gap-x-6 gap-y-2 text-sm @lg:grid-cols-2">
            <div className="min-w-0">
              <dt className="text-muted">Conta</dt>
              <dd className="truncate font-medium">
                {c.accountReference ?? "—"}
              </dd>
            </div>
            <div>
              <dt className="text-muted">Última consulta</dt>
              <dd className="font-medium">
                {c.lastSyncAt
                  ? formatDateTime(c.lastSyncAt)
                  : "Ainda não consultado"}
              </dd>
            </div>
            <div>
              <dt className="text-muted">Faturas importadas</dt>
              <dd className="font-medium">
                {c.importedCount}
                {c.pendingReviewCount > 0 && (
                  <>
                    {" · "}
                    <Link
                      href="/app/importacoes?status=REVISAO"
                      className="text-brand-700 underline"
                    >
                      {c.pendingReviewCount} aguardando revisão
                    </Link>
                  </>
                )}
              </dd>
            </div>
            <div>
              <dt className="text-muted">Autorizado em</dt>
              <dd className="font-medium">
                {c.consentAt ? formatDateTime(c.consentAt) : "—"}
              </dd>
            </div>
          </dl>

          {c.lastErrorCode && syncErrors[c.lastErrorCode] && (
            <Alert tone="warn">{syncErrors[c.lastErrorCode]}</Alert>
          )}
          {polling && (
            <p className="text-sm text-muted" role="status">
              Consultando… o resultado aparece aqui em alguns segundos.
            </p>
          )}
          {!polling &&
            c.lastSyncAt &&
            !c.lastErrorCode &&
            c.lastSyncFound !== null && (
              <Alert tone={(c.lastSyncImported ?? 0) > 0 ? "success" : "info"}>
                {c.lastSyncFound === 1
                  ? "1 fatura encontrada"
                  : `${c.lastSyncFound} faturas encontradas`}
                {c.lastSyncOpen !== null && ` (${c.lastSyncOpen} em aberto)`} ·{" "}
                {(c.lastSyncImported ?? 0) === 0 ? (
                  "nenhuma nova para revisar."
                ) : (
                  <>
                    {c.lastSyncImported === 1
                      ? "1 nova"
                      : `${c.lastSyncImported} novas`}
                    .{" "}
                    <Link
                      href="/app/importacoes?status=REVISAO"
                      className="font-semibold underline"
                    >
                      Revisar em Importações
                    </Link>
                  </>
                )}
              </Alert>
            )}

          <fieldset className="flex flex-col gap-3 border-t border-line pt-4">
            <legend className="sr-only">Consulta</legend>
            <label className="flex items-center gap-2 text-sm">
              <input
                type="checkbox"
                className="h-4 w-4 accent-brand-600"
                checked={c.syncEnabled}
                disabled={patch.isPending}
                onChange={(e) =>
                  patch.mutate({ syncEnabled: e.target.checked })
                }
              />
              Consultar automaticamente a cada {p.syncIntervalHours} horas
            </label>
            <SelectField
              label="Período de busca (pelo vencimento)"
              hint={
                c.searchSince
                  ? `A próxima consulta busca vencimentos a partir de ${formatDate(c.searchSince)}.`
                  : undefined
              }
              className="max-w-xs"
              value={String(c.initialDays)}
              disabled={patch.isPending}
              onChange={(e) =>
                patch.mutate({ initialDays: Number(e.target.value) })
              }
              options={[30, 60, 90, 180, 365].map((d) => ({
                value: String(d),
                label: `${d} dias`,
              }))}
            />
            {patch.isError && (
              <p className="text-sm text-danger" role="alert">
                {errorText(patch.error)}
              </p>
            )}
            <div className="flex flex-wrap gap-2">
              <Button
                onClick={() => sync.mutate(false)}
                loading={sync.isPending || polling}
              >
                {polling ? "Consultando…" : "Consultar agora"}
              </Button>
              <Button
                variant="secondary"
                onClick={() => sync.mutate(true)}
                disabled={sync.isPending || polling}
              >
                Buscar de novo nos últimos {c.initialDays} dias
              </Button>
              <Button
                variant="secondary"
                onClick={() => setDisconnectOpen(true)}
              >
                Desconectar
              </Button>
            </div>
            {sync.isError && (
              <p className="text-sm text-danger" role="alert">
                {errorText(sync.error)}
              </p>
            )}
          </fieldset>
        </>
      )}

      <Modal
        open={disconnectOpen}
        onClose={() => setDisconnectOpen(false)}
        title={`Desconectar ${p.name}?`}
        footer={
          <>
            <Button
              variant="secondary"
              onClick={() => setDisconnectOpen(false)}
            >
              Cancelar
            </Button>
            <Button
              variant="danger"
              onClick={() => disconnect.mutate()}
              loading={disconnect.isPending}
            >
              {p.revokesRemotely ? "Desconectar e revogar" : "Desconectar"}
            </Button>
          </>
        }
      >
        <div className="flex flex-col gap-3 text-sm">
          {p.revokesRemotely ? (
            <p>
              O CentralPay pede ao provedor para revogar o acesso e apaga a
              credencial guardada. Nenhuma fatura nova será consultada.
            </p>
          ) : (
            <p>
              O CentralPay para de consultar e apaga a referência guardada. O
              acesso continua ativo no provedor: para encerrá-lo, revogue em
              Pluggy Passport → Acesso via API (ou no app do seu banco).
            </p>
          )}
          <p>As contas que você já confirmou continuam.</p>
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-0.5 h-4 w-4 accent-brand-600"
              checked={discard}
              onChange={(e) => setDiscard(e.target.checked)}
            />
            <span>
              Descartar também as faturas deste provedor que ainda aguardam
              revisão ({c?.pendingReviewCount ?? 0})
            </span>
          </label>
          {disconnect.isError && (
            <Alert tone="danger">{errorText(disconnect.error)}</Alert>
          )}
        </div>
      </Modal>
    </Card>
  );
}
