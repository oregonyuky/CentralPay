"use client";

import Link from "next/link";
import { useState, type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Alert, Button, Card, InputField, Modal, SelectField, cx, errorText, useToast } from "@/components/ui";
import { ApiError, api } from "@/lib/api";
import { formatDate, formatDateTime } from "@/lib/format";
import { keys, useIntegrations, useSuppliers } from "@/lib/queries";
import type { Integration, IntegrationStatus } from "@/lib/types";

const statusText: Record<IntegrationStatus, { label: string; tone: string }> = {
  NAO_CONECTADA: { label: "Não conectado", tone: "bg-slate-100 text-slate-600" },
  DESCONECTADA: { label: "Desconectado", tone: "bg-slate-100 text-slate-600" },
  ATIVA: { label: "Conectado", tone: "bg-brand-50 text-brand-700" },
  REQUER_RECONEXAO: { label: "Reconexão necessária", tone: "bg-warn-50 text-warn" },
};

/** Motivos que voltam no redirecionamento do Google (?gmail=erro&motivo=...). */
export const gmailReturnMessages: Record<string, string> = {
  AUTORIZACAO_NEGADA: "Você não autorizou o acesso. Nada foi conectado.",
  STATE_INVALIDO: "O pedido de conexão expirou ou não é desta sessão. Tente conectar de novo.",
  SESSAO_EXPIRADA: "Sua sessão expirou durante a conexão. Entre e tente de novo.",
  SEM_ACESSO_OFFLINE: "O Google não liberou o acesso contínuo. Remova o CentralPay em myaccount.google.com/permissions e conecte de novo.",
  AUTORIZACAO_RECUSADA: "O Google recusou a autorização. Tente de novo.",
  AUTORIZACAO_REVOGADA: "O Google recusou a autorização. Tente de novo.",
  GOOGLE_INDISPONIVEL: "O Google não respondeu. Tente de novo em alguns minutos.",
};

const syncErrors: Record<string, string> = {
  AUTORIZACAO_REVOGADA: "O acesso foi revogado ou expirou no Google.",
  ESCOPO_INSUFICIENTE: "A autorização não inclui a leitura de mensagens.",
  GMAIL_INDISPONIVEL: "O Gmail não respondeu na última tentativa; o sistema tenta de novo sozinho.",
};

export function GmailCard({ returnStatus, returnReason }: { returnStatus?: string | null; returnReason?: string | null }) {
  const qc = useQueryClient();
  const toast = useToast();
  // Depois de "Sincronizar agora": consulta até o worker registrar a nova sincronização (ele roda a cada ~15 s).
  const [syncFrom, setSyncFrom] = useState<{ lastSyncAt: string | null } | null>(null);
  // Termina quando há nova sincronização, um erro novo ou a conexão deixa de estar ativa.
  const running = (g: Integration | undefined) => syncFrom !== null && g?.status === "ATIVA" && g.lastSyncAt === syncFrom.lastSyncAt && !g.lastErrorCode;
  const integrations = useIntegrations({ pollWhile: (list) => running(list?.find((i) => i.type === "GMAIL")) });
  const gmail = integrations.data?.find((i) => i.type === "GMAIL");
  const polling = running(gmail);
  const [disconnectOpen, setDisconnectOpen] = useState(false);
  const [discard, setDiscard] = useState(false);

  const refresh = (data: Integration) => qc.setQueryData<Integration[]>(keys.integrations, (old) => (old ?? []).map((i) => (i.type === data.type ? data : i)));

  const connect = useMutation({
    mutationFn: () => api<{ authorizationUrl: string }>("/integrations/gmail/connect", { method: "POST" }),
    // Navegação de topo para o Google (ou, em teste, direto ao retorno).
    onSuccess: (r) => window.location.assign(r.authorizationUrl),
  });
  const sync = useMutation({
    mutationFn: ({ id, full = false }: { id: string; full?: boolean }) =>
      api<Integration>(`/integrations/${id}/sync${full ? "?full=true" : ""}`, { method: "POST" }),
    onSuccess: (data) => {
      refresh(data);
      toast("Sincronização iniciada. As faturas novas aparecem em Importações para revisão.");
      setSyncFrom({ lastSyncAt: data.lastSyncAt });
      window.setTimeout(() => setSyncFrom(null), 90_000);
    },
  });
  const patch = useMutation({
    mutationFn: ({ id, body }: { id: string; body: { syncEnabled?: boolean; initialDays?: number } }) =>
      api<Integration>(`/integrations/${id}`, { method: "PATCH", body }),
    onSuccess: refresh,
  });
  const disconnect = useMutation({
    mutationFn: (id: string) => api<Integration>(`/integrations/${id}/disconnect`, { method: "POST", body: { discardPendingImports: discard } }),
    onSuccess: (data) => {
      refresh(data);
      setDisconnectOpen(false);
      qc.invalidateQueries({ queryKey: ["imports"] });
      toast("Gmail desconectado e acesso revogado.");
    },
  });

  if (integrations.isPending) {
    return (
      <Card as="article">
        <h2 className="font-semibold">Gmail</h2>
        <p className="mt-2 text-sm text-muted">Carregando…</p>
      </Card>
    );
  }
  if (integrations.isError || !gmail) {
    return (
      <Card as="article">
        <h2 className="font-semibold">Gmail</h2>
        <Alert tone="danger">{errorText(integrations.error)}</Alert>
      </Card>
    );
  }

  const status = statusText[gmail.status];
  const connected = gmail.status === "ATIVA";
  const activeRules = gmail.rules.filter((r) => r.active).length;

  return (
    <Card as="article" className="@container flex flex-col gap-4 md:col-span-2">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h2 className="font-semibold">Gmail</h2>
          <p className="text-sm text-muted">Faturas em PDF ou imagem enviadas pelos remetentes que você cadastrar entram na fila de revisão.</p>
        </div>
        <span className={cx("shrink-0 rounded-full px-2 py-0.5 text-xs font-semibold", status.tone)}>{status.label}</span>
      </div>

      {returnStatus === "conectado" && connected && <Alert tone="success">Gmail conectado. Agora cadastre os remetentes das suas faturas.</Alert>}
      {returnStatus === "erro" && <Alert tone="danger">{gmailReturnMessages[returnReason ?? ""] ?? "Não foi possível conectar o Gmail."}</Alert>}
      {gmail.testMode && (
        <Alert tone="info" title="Ambiente de teste">
          Esta instalação usa uma caixa de e-mail simulada, com mensagens fictícias. Nenhum dado sai para o Google.
        </Alert>
      )}

      {gmail.status === "REQUER_RECONEXAO" && (
        <Alert tone="warn" title="Reconecte para continuar recebendo faturas">
          {syncErrors[gmail.lastErrorCode ?? ""] ?? "O acesso ao Gmail não está mais válido."} Suas regras foram mantidas.
        </Alert>
      )}

      {!connected && <Consent />}

      {!gmail.available ? (
        <Alert tone="warn">A conexão com o Gmail ainda não foi configurada neste servidor. Quem administra a instalação deve seguir o README (seção Gmail).</Alert>
      ) : !connected ? (
        <div>
          <Button onClick={() => connect.mutate()} loading={connect.isPending}>
            {gmail.status === "REQUER_RECONEXAO" ? "Reconectar Gmail" : "Conectar Gmail"}
          </Button>
          {connect.isError && <p className="mt-2 text-sm text-danger" role="alert">{errorText(connect.error)}</p>}
        </div>
      ) : (
        <>
          <dl className="grid gap-x-6 gap-y-2 text-sm @lg:grid-cols-2">
            <div className="min-w-0">
              <dt className="text-muted">Conta</dt>
              <dd className="truncate font-medium">{gmail.accountReference ?? "—"}</dd>
            </div>
            <div>
              <dt className="text-muted">Última sincronização</dt>
              <dd className="font-medium">{gmail.lastSyncAt ? formatDateTime(gmail.lastSyncAt) : "Ainda não sincronizado"}</dd>
            </div>
            <div>
              <dt className="text-muted">Importadas por e-mail</dt>
              <dd className="font-medium">
                {gmail.importedCount}
                {gmail.pendingReviewCount > 0 && (
                  <>
                    {" · "}
                    <Link href="/app/importacoes?status=REVISAO" className="text-brand-700 underline">
                      {gmail.pendingReviewCount} aguardando revisão
                    </Link>
                  </>
                )}
              </dd>
            </div>
            <div>
              <dt className="text-muted">Autorizado em</dt>
              <dd className="font-medium">{gmail.consentAt ? formatDateTime(gmail.consentAt) : "—"}</dd>
            </div>
          </dl>
          {gmail.lastErrorCode && syncErrors[gmail.lastErrorCode] && <Alert tone="warn">{syncErrors[gmail.lastErrorCode]}</Alert>}
          {polling && <p className="text-sm text-muted" role="status">Sincronizando… o resultado aparece aqui em alguns segundos.</p>}
          {!polling && gmail.lastSyncAt && !gmail.lastErrorCode && gmail.lastSyncMessages !== null && <SyncResult integration={gmail} />}
        </>
      )}

      {gmail.id && gmail.status !== "NAO_CONECTADA" && gmail.status !== "DESCONECTADA" && (
        <>
          <Rules integration={gmail} onChange={refresh} />

          <fieldset className="flex flex-col gap-3 border-t border-line pt-4">
            <legend className="sr-only">Sincronização</legend>
            <label className="flex items-start gap-2 text-sm">
              <input
                type="checkbox"
                className="mt-0.5 h-4 w-4 accent-brand-600"
                checked={gmail.syncEnabled}
                disabled={patch.isPending || !connected}
                onChange={(e) => patch.mutate({ id: gmail.id!, body: { syncEnabled: e.target.checked } })}
              />
              <span>
                Sincronizar automaticamente a cada {gmail.syncIntervalHours} horas
                <span className="block text-xs text-muted">Desligado por padrão. Sem isso, o Gmail só é lido quando você pedir.</span>
              </span>
            </label>
            <SelectField
              label="Período de busca"
              hint="Até onde voltar na primeira sincronização e no botão “Buscar de novo”. Mudar o período já refaz a busca."
              className="max-w-xs"
              value={String(gmail.initialDays)}
              disabled={patch.isPending}
              onChange={(e) => patch.mutate({ id: gmail.id!, body: { initialDays: Number(e.target.value) } })}
              options={[30, 60, 90, 180, 365].map((d) => ({ value: String(d), label: `${d} dias` }))}
            />
            {patch.isError && <p className="text-sm text-danger" role="alert">{errorText(patch.error)}</p>}
            <div className="flex flex-wrap gap-2">
              <Button onClick={() => sync.mutate({ id: gmail.id! })} loading={sync.isPending || polling} disabled={!connected || activeRules === 0}>
                {polling ? "Sincronizando…" : "Sincronizar agora"}
              </Button>
              <Button
                variant="secondary"
                onClick={() => sync.mutate({ id: gmail.id!, full: true })}
                disabled={!connected || activeRules === 0 || sync.isPending || polling}
              >
                Buscar de novo nos últimos {gmail.initialDays} dias
              </Button>
              <Button variant="secondary" onClick={() => setDisconnectOpen(true)}>
                Desconectar
              </Button>
            </div>
            {connected && activeRules === 0 && <p className="text-sm text-muted">Cadastre ao menos um remetente para sincronizar.</p>}
            {sync.isError && <p className="text-sm text-danger" role="alert">{errorText(sync.error)}</p>}
          </fieldset>
        </>
      )}

      <Modal
        open={disconnectOpen}
        onClose={() => setDisconnectOpen(false)}
        title="Desconectar o Gmail?"
        footer={
          <>
            <Button variant="secondary" onClick={() => setDisconnectOpen(false)}>
              Cancelar
            </Button>
            <Button variant="danger" onClick={() => gmail.id && disconnect.mutate(gmail.id)} loading={disconnect.isPending}>
              Desconectar e revogar
            </Button>
          </>
        }
      >
        <div className="flex flex-col gap-3 text-sm">
          <p>O CentralPay pede ao Google para revogar o acesso e apaga o token guardado. Nenhum e-mail novo será lido.</p>
          <p>As contas que você já confirmou continuam. As regras ficam guardadas para uma nova conexão.</p>
          <label className="flex items-start gap-2">
            <input type="checkbox" className="mt-0.5 h-4 w-4 accent-brand-600" checked={discard} onChange={(e) => setDiscard(e.target.checked)} />
            <span>Descartar também as importações do Gmail que ainda aguardam revisão ({gmail.pendingReviewCount})</span>
          </label>
          {disconnect.isError && <Alert tone="danger">{errorText(disconnect.error)}</Alert>}
        </div>
      </Modal>
    </Card>
  );
}

/** Resultado da última sincronização, com o que conferir quando nada chega. */
function SyncResult({ integration: g }: { integration: Integration }) {
  const messages = g.lastSyncMessages ?? 0;
  const imported = g.lastSyncImported ?? 0;
  const found = g.lastSyncFound ?? 0;
  const bySubject = g.lastSyncSubjectRejected ?? 0;
  if (messages === 0 && found > 0) {
    return (
      <Alert tone="warn" title={`O Gmail encontrou ${found === 1 ? "1 e-mail" : `${found} e-mails`}, mas a regra recusou`}>
        {bySubject > 0 ? (
          <p>
            {bySubject === found ? "Todos foram recusados" : `${bySubject} foram recusados`} pelos <strong>termos do assunto</strong> da regra. Todos os
            termos precisam aparecer no assunto do e-mail (maiúsculas e acentos não importam). Edite a regra e apague os termos, ou use uma palavra
            que sempre está no assunto, como “aluguel”; a regra corrigida busca o período de novo.
          </p>
        ) : (
          <p>
            O endereço de quem enviou não é exatamente o cadastrado. Abra um desses e-mails no Gmail e confira o remetente, ou cadastre o domínio
            inteiro (ex.: @empresa.com.br).
          </p>
        )}
      </Alert>
    );
  }
  if (messages === 0) {
    return (
      <Alert tone="warn" title="Nenhum e-mail encontrado na última sincronização">
        <p>
          Depois da primeira leitura, cada sincronização procura só e-mails novos
          {g.searchSince ? ` (a próxima, a partir de ${formatDate(g.searchSince.slice(0, 10))})` : ""}. Para procurar também os antigos, até{" "}
          {g.initialDays} dias atrás, use <strong>Buscar de novo nos últimos {g.initialDays} dias</strong>; o período vai até 365 dias. Se mesmo
          assim nada chegar, confira:
        </p>
        <ul className="mt-1 list-disc pl-5">
          <li>
            o endereço do remetente: abra o e-mail no Gmail e clique no nome de quem enviou. Esse endereço pode ser diferente do contato que aparece no
            texto. Se tiver dúvida, cadastre o domínio inteiro (ex.: @empresa.com.br);
          </li>
          <li>se a fatura vem anexada (PDF ou imagem); links para baixar não são seguidos;</li>
          <li>se o e-mail está dentro do período de busca, logo abaixo.</li>
        </ul>
      </Alert>
    );
  }
  return (
    <Alert tone={imported > 0 ? "success" : "info"}>
      {messages === 1 ? "1 e-mail encontrado" : `${messages} e-mails encontrados`} dos remetentes cadastrados ·{" "}
      {imported === 0 ? (
        "nenhuma fatura nova (já importadas antes ou sem anexo PDF/imagem válido)."
      ) : (
        <>
          {imported === 1 ? "1 fatura nova" : `${imported} faturas novas`}.{" "}
          <Link href="/app/importacoes" className="font-semibold underline">
            Revisar em Importações
          </Link>
        </>
      )}
    </Alert>
  );
}

function Consent() {
  return (
    <div className="rounded-lg border border-line bg-canvas p-3 text-sm">
      <p className="font-medium">O que o CentralPay acessa</p>
      <ul className="mt-1 list-disc pl-5 text-muted">
        <li>Somente leitura: não envia, apaga nem altera e-mails.</li>
        <li>Só busca mensagens com anexo dos remetentes que você cadastrar.</li>
        <li>Guarda apenas o anexo da fatura, o remetente e a data. O texto do e-mail não é guardado.</li>
        <li>Toda fatura importada passa pela sua revisão antes de virar conta.</li>
        <li>Você pode desconectar quando quiser; o acesso é revogado no Google.</li>
      </ul>
      <p className="mt-2 text-xs text-muted">
        O Google mostra o pedido como &quot;Ler seus e-mails&quot;. Detalhes na{" "}
        <Link href="/politica-de-privacidade" className="underline">
          política de privacidade
        </Link>
        .
      </p>
    </div>
  );
}

function Rules({ integration, onChange }: { integration: Integration; onChange: (i: Integration) => void }) {
  const suppliers = useSuppliers();
  const toast = useToast();
  const [sender, setSender] = useState("");
  const [supplierId, setSupplierId] = useState("");
  const [terms, setTerms] = useState("");
  const [errors, setErrors] = useState<Record<string, string[]>>({});

  const add = useMutation({
    mutationFn: () =>
      api<Integration>(`/integrations/${integration.id}/rules`, { method: "POST", body: { senderPattern: sender, supplierId: supplierId || null, subjectTerms: terms || null } }),
    onSuccess: (data) => {
      onChange(data);
      setSender("");
      setTerms("");
      setErrors({});
      toast("Remetente cadastrado.");
    },
    onError: (e) => setErrors(e instanceof ApiError ? e.fieldErrors : {}),
  });
  const toggle = useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api<Integration>(`/integrations/${integration.id}/rules/${id}`, { method: "PATCH", body: { active } }),
    onSuccess: onChange,
  });
  const remove = useMutation({
    mutationFn: (id: string) => api<Integration>(`/integrations/${integration.id}/rules/${id}`, { method: "DELETE" }),
    onSuccess: (data) => {
      onChange(data);
      toast("Remetente removido.");
    },
  });

  const submit = (e: FormEvent) => {
    e.preventDefault();
    add.mutate();
  };
  const supplierOptions = (suppliers.data ?? []).map((s) => ({ value: s.id, label: s.name }));
  const generalError = add.isError && !(add.error instanceof ApiError && Object.keys(add.error.fieldErrors).length > 0) ? errorText(add.error) : null;

  return (
    <section className="flex flex-col gap-3 border-t border-line pt-4" aria-labelledby="gmail-rules">
      <div>
        <h3 id="gmail-rules" className="font-semibold">
          Remetentes autorizados
        </h3>
        <p className="text-sm text-muted">Só e-mails destes endereços (ou domínios) são lidos. Cada remetente fica ligado a um fornecedor.</p>
      </div>
      {integration.rules.length > 0 && (
        <ul className="divide-y divide-line rounded-lg border border-line">
          {integration.rules.map((r) => (
            <li key={r.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm">
              <span className={cx("min-w-0", !r.active && "text-muted")}>
                <span className="block truncate font-medium">{r.senderPattern.startsWith("@") ? `Qualquer endereço ${r.senderPattern}` : r.senderPattern}</span>
                <span className="block truncate text-xs text-muted">
                  {r.supplierName ?? "Fornecedor"}
                  {r.subjectTerms && ` · assunto com "${r.subjectTerms}"`}
                  {!r.active && " · pausado"}
                </span>
              </span>
              <span className="flex gap-2">
                <Button size="sm" variant="secondary" onClick={() => toggle.mutate({ id: r.id, active: !r.active })} aria-label={`${r.active ? "Pausar" : "Ativar"} ${r.senderPattern}`}>
                  {r.active ? "Pausar" : "Ativar"}
                </Button>
                <Button size="sm" variant="secondary" onClick={() => remove.mutate(r.id)} aria-label={`Remover ${r.senderPattern}`}>
                  Remover
                </Button>
              </span>
            </li>
          ))}
        </ul>
      )}
      <form onSubmit={submit} className="grid items-start gap-3 *:min-w-0 @xl:grid-cols-[1fr_1fr_1fr_auto]" noValidate>
        <InputField
          label="E-mail ou domínio do remetente"
          placeholder="faturas@empresa.com.br"
          value={sender}
          onChange={(e) => setSender(e.target.value)}
          error={errors.senderPattern?.[0]}
          required
          autoComplete="off"
          inputMode="email"
        />
        <SelectField
          label="Fornecedor"
          value={supplierId}
          onChange={(e) => setSupplierId(e.target.value)}
          options={supplierOptions}
          placeholder={supplierOptions.length === 0 ? "Cadastre um fornecedor" : "Escolha"}
          error={errors.supplierId?.[0]}
          required
        />
        <InputField label="Palavras no assunto (opcional)" placeholder="fatura" value={terms} onChange={(e) => setTerms(e.target.value)} error={errors.subjectTerms?.[0]} autoComplete="off" />
        <Button type="submit" className="@xl:mt-6" loading={add.isPending}>
          Adicionar
        </Button>
      </form>
      {supplierOptions.length === 0 && !suppliers.isPending && (
        <p className="text-sm text-muted">
          Nenhum fornecedor ainda.{" "}
          <Link href="/app/fornecedores" className="text-brand-700 underline">
            Cadastrar fornecedor
          </Link>
        </p>
      )}
      {generalError && (
        <p className="text-sm text-danger" role="alert">
          {generalError}
        </p>
      )}
    </section>
  );
}
