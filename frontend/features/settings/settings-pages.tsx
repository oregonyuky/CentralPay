"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useFilters } from "@/components/providers";
import { Alert, Button, Card, EmptyState, ErrorMessage, InputField, Loading, Modal, PageHeader, Pagination, SelectField, cx, errorText, useToast } from "@/components/ui";
import { ApiError, api, downloadFile, qs, resetCsrf } from "@/lib/api";
import { formatDateTime, formatMonth } from "@/lib/format";
import { useCategories, useMe, useNotificationPreferences, useNotifications, usePrivacyRequests, useSuppliers } from "@/lib/queries";
import type { Me } from "@/lib/types";
import { GmailCard } from "../integrations/gmail-card";

// ---------- Notificações (RF-064/065) ----------

const kindLabels = {
  VENCIMENTO_PROXIMO: "Vencimento próximo",
  VENCE_HOJE: "Vence hoje",
  ATRASO: "Atraso",
  REVISAO_PENDENTE: "Revisão pendente",
  INTEGRACAO: "Integração",
};

export function NotificationsPage() {
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [page, setPage] = useState(1);
  const list = useNotifications({ unreadOnly, page, pageSize: 20 });
  const qc = useQueryClient();
  const toast = useToast();
  const markRead = useMutation({
    mutationFn: (id: string) => api(`/notifications/${id}/read`, { method: "POST" }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["notifications"] }),
  });
  const markAll = useMutation({
    mutationFn: () => api("/notifications/read-all", { method: "POST" }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["notifications"] });
      toast("Todas marcadas como lidas.");
    },
  });

  return (
    <div>
      <PageHeader
        title="Notificações"
        description="Lembretes de vencimento, atraso e revisões pendentes. Antecedências configuráveis em Configurações."
        actions={
          <Button variant="secondary" onClick={() => markAll.mutate()} loading={markAll.isPending} disabled={!list.data?.unreadCount}>
            Marcar todas como lidas
          </Button>
        }
      />
      <label className="mb-3 flex items-center gap-2 text-sm">
        <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={unreadOnly} onChange={(e) => (setUnreadOnly(e.target.checked), setPage(1))} />
        Somente não lidas
      </label>
      {list.isPending ? (
        <Loading />
      ) : list.isError ? (
        <ErrorMessage error={list.error} onRetry={() => list.refetch()} />
      ) : list.data.page.items.length === 0 ? (
        <EmptyState title="Nenhuma notificação" description="Os lembretes são gerados diariamente para contas em aberto com vencimento confirmado." />
      ) : (
        <>
          <ul className="divide-y divide-line rounded-xl border border-line bg-white">
            {list.data.page.items.map((n) => (
              <li key={n.id} className={cx("flex flex-wrap items-start justify-between gap-3 px-4 py-3 text-sm", !n.readAt && "bg-brand-50/50")}>
                <span className="min-w-0">
                  <span className="flex items-center gap-2">
                    {!n.readAt && (
                      <>
                        <span className="h-2 w-2 rounded-full bg-brand-600" aria-hidden="true" />
                        <span className="sr-only">Não lida:</span>
                      </>
                    )}
                    <span className={cx("font-semibold", n.kind === "ATRASO" && "text-danger")}>{n.title}</span>
                    <span className="text-xs text-muted">{kindLabels[n.kind]}</span>
                  </span>
                  <span className="block">{n.message}</span>
                  <span className="text-xs text-muted">{formatDateTime(n.scheduledFor)}</span>
                </span>
                <span className="flex items-center gap-2">
                  {n.invoiceId && (
                    <Link href={`/app/contas/${n.invoiceId}`} onClick={() => !n.readAt && markRead.mutate(n.id)} className="font-medium text-brand-700 underline">
                      Abrir conta
                    </Link>
                  )}
                  {!n.readAt && (
                    <Button variant="ghost" size="sm" onClick={() => markRead.mutate(n.id)}>
                      Marcar como lida
                    </Button>
                  )}
                </span>
              </li>
            ))}
          </ul>
          <Pagination page={list.data.page.page} totalPages={list.data.page.totalPages} onChange={setPage} />
        </>
      )}
    </div>
  );
}

// ---------- Relatórios (RF-066) ----------

export function ReportsPage() {
  const { month, residenceId } = useFilters();
  const categories = useCategories(true);
  const suppliers = useSuppliers(true);
  const toast = useToast();
  const [form, setForm] = useState({ scope: "month", view: "efetivas", categoryId: "", supplierId: "" });
  const [busy, setBusy] = useState(false);

  async function exportCsv() {
    setBusy(true);
    try {
      const params = {
        month: form.scope === "month" ? month : undefined,
        view: form.view,
        residenceId: residenceId || undefined,
        categoryId: form.categoryId || undefined,
        supplierId: form.supplierId || undefined,
      };
      await downloadFile(`/reports/invoices.csv${qs(params)}`, "faturas.csv");
      toast("Exportação gerada.");
    } catch (e) {
      toast(errorText(e), "danger");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Relatórios" description="Exporte suas contas em CSV para planilhas." />
      <Card>
        <h2 className="mb-4 text-lg font-semibold">Exportar faturas (CSV)</h2>
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <SelectField
            label="Período"
            value={form.scope}
            onChange={(e) => setForm({ ...form, scope: e.target.value })}
            options={[
              { value: "month", label: `Competência ${formatMonth(month)}` },
              { value: "all", label: "Todas as competências" },
            ]}
          />
          <SelectField
            label="Situação"
            value={form.view}
            onChange={(e) => setForm({ ...form, view: e.target.value })}
            options={[
              { value: "efetivas", label: "Efetivas" },
              { value: "previsoes", label: "Previsões" },
              { value: "rascunhos", label: "Rascunhos" },
              { value: "canceladas", label: "Canceladas" },
              { value: "todas", label: "Todas" },
            ]}
          />
          <SelectField label="Categoria" value={form.categoryId} onChange={(e) => setForm({ ...form, categoryId: e.target.value })} options={(categories.data ?? []).map((c) => ({ value: c.id, label: c.name }))} placeholder="Todas" />
          <SelectField label="Fornecedor" value={form.supplierId} onChange={(e) => setForm({ ...form, supplierId: e.target.value })} options={(suppliers.data ?? []).map((s) => ({ value: s.id, label: s.name }))} placeholder="Todos" />
        </div>
        <p className="mt-3 text-xs text-muted">
          Formato: UTF-8, separador &ldquo;;&rdquo;, datas AAAA-MM-DD e valores com vírgula decimal (ex.: 1680,40). Textos iniciados por =, +, - ou @ são neutralizados para não executar como fórmula.
          Códigos de pagamento não são exportados. O filtro de residência do cabeçalho é aplicado.
        </p>
        <div className="mt-4">
          <Button onClick={exportCsv} loading={busy}>
            Baixar CSV
          </Button>
        </div>
      </Card>
      <Card>
        <h2 className="text-lg font-semibold">Relatório mensal em PDF e previsão de despesas</h2>
        <p className="mt-1 text-sm text-muted">Indisponível nesta versão (previsto como melhoria opcional na fase 3).</p>
      </Card>
    </div>
  );
}

// ---------- Integrações (RF-037 a RF-042; fases 3 e 4 indisponíveis) ----------

export function IntegrationsPage() {
  const params = useSearchParams();
  const items = [
    {
      name: "Leitura automática de faturas",
      phase: "Fase 2",
      available: true,
      text: "Ao importar um PDF, vencimento, valor e código de pagamento são sugeridos na revisão. Imagens e PDFs escaneados dependem do OCR, opcional no servidor.",
    },
    { name: "DDA e APIs de fornecedores", phase: "Fase 3", text: "Consulta de boletos registrados e faturas, quando contratualmente disponível." },
    { name: "Pagamento por parceiro autorizado", phase: "Fase 4", text: "Iniciação de pagamento com consentimento, homologação e aprovação explícita." },
  ];
  return (
    <div>
      <PageHeader title="Integrações" description="Conexões opcionais. Nada é lido sem a sua autorização, e tudo o que chega passa pela sua revisão." />
      <ul className="grid gap-3 *:min-w-0 md:grid-cols-2">
        <li className="md:col-span-2">
          <GmailCard returnStatus={params.get("gmail")} returnReason={params.get("motivo")} />
        </li>
        {items.map((i) => (
          <li key={i.name}>
            <Card as="article" className="h-full">
              <div className="flex items-start justify-between gap-2">
                <h2 className="font-semibold">{i.name}</h2>
                {i.available ? (
                  <span className="rounded-full bg-brand-50 px-2 py-0.5 text-xs font-semibold text-brand-700">Disponível</span>
                ) : (
                  <span className="rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold text-slate-600">Indisponível · {i.phase}</span>
                )}
              </div>
              <p className="mt-2 text-sm text-muted">{i.text}</p>
              {i.available ? (
                <Link href="/app/importacoes" className="mt-4 inline-block rounded-lg border border-line px-3 py-1.5 text-sm font-medium hover:bg-canvas">
                  Importar documento
                </Link>
              ) : (
                <Button variant="secondary" size="sm" className="mt-4" disabled title="Disponível em uma fase futura">
                  Conectar (indisponível)
                </Button>
              )}
            </Card>
          </li>
        ))}
      </ul>
    </div>
  );
}

// ---------- Configurações (RF-005, RF-006, RF-064) ----------

const timeZones = ["America/Sao_Paulo", "America/Manaus", "America/Cuiaba", "America/Belem", "America/Fortaleza", "America/Recife", "America/Bahia", "America/Rio_Branco", "America/Noronha", "America/Porto_Velho", "America/Boa_Vista"];

export function SettingsPage() {
  const me = useMe();
  if (me.isPending) return <Loading />;
  if (me.isError) return <ErrorMessage error={me.error} />;
  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Configurações" />
      <EmailChangeConfirmation />
      <ProfileCard me={me.data} />
      <PasswordCard />
      <EmailCard me={me.data} />
      <NotificationPrefsCard />
      <PrivacyCard />
    </div>
  );
}

function EmailChangeConfirmation() {
  const params = useSearchParams();
  const router = useRouter();
  const qc = useQueryClient();
  const toast = useToast();
  const email = params.get("confirmEmail");
  const token = params.get("token");
  const confirm = useMutation({
    mutationFn: () => api("/profile/email/confirm", { method: "POST", body: { newEmail: email, token } }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["me"] });
      toast("E-mail atualizado.");
      router.replace("/app/configuracoes");
    },
  });
  if (!email || !token) return null;
  return (
    <Alert tone="info" title="Confirmar novo e-mail">
      <p>Confirme a troca do e-mail da conta para {email}.</p>
      {confirm.isError && <p className="mt-1 font-medium text-danger">{errorText(confirm.error)}</p>}
      <Button size="sm" className="mt-2" onClick={() => confirm.mutate()} loading={confirm.isPending}>
        Confirmar troca
      </Button>
    </Alert>
  );
}

function ProfileCard({ me }: { me: Me }) {
  const [name, setName] = useState(me.name);
  const [timeZone, setTimeZone] = useState(me.timeZone);
  const qc = useQueryClient();
  const toast = useToast();
  const save = useMutation({
    mutationFn: () => api<Me>("/profile", { method: "PATCH", body: { name, timeZone } }),
    onSuccess: () => {
      qc.invalidateQueries();
      toast("Perfil atualizado.");
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Card>
      <h2 className="mb-4 text-lg font-semibold">Perfil</h2>
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <InputField label="Nome" value={name} onChange={(e) => setName(e.target.value)} error={err?.fieldError("name")} required maxLength={100} />
        <SelectField
          label="Fuso horário"
          value={timeZone}
          onChange={(e) => setTimeZone(e.target.value)}
          options={(timeZones.includes(me.timeZone) ? timeZones : [me.timeZone, ...timeZones]).map((t) => ({ value: t, label: t.replace("America/", "").replace("_", " ") }))}
          error={err?.fieldError("timeZone")}
          hint="Usado para atrasos, lembretes e o mês corrente."
        />
        <p className="text-sm text-muted sm:col-span-2">
          E-mail: <strong>{me.email}</strong> · política aceita em {formatDateTime(me.policyAcceptedAt)} (versão {me.policyVersion})
        </p>
        <div className="sm:col-span-2">
          <Button type="submit" loading={save.isPending}>
            Salvar perfil
          </Button>
        </div>
      </form>
    </Card>
  );
}

function PasswordCard() {
  const [form, setForm] = useState({ currentPassword: "", newPassword: "" });
  const toast = useToast();
  const save = useMutation({
    mutationFn: () => api("/profile/password", { method: "POST", body: form }),
    onSuccess: () => {
      resetCsrf();
      setForm({ currentPassword: "", newPassword: "" });
      toast("Senha alterada. Outras sessões foram encerradas.");
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Card>
      <h2 className="mb-4 text-lg font-semibold">Senha</h2>
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        {err && Object.keys(err.fieldErrors).length === 0 && (
          <div className="sm:col-span-2">
            <Alert tone="danger">{err.message}</Alert>
          </div>
        )}
        <InputField label="Senha atual" type="password" autoComplete="current-password" value={form.currentPassword} onChange={(e) => setForm({ ...form, currentPassword: e.target.value })} error={err?.fieldError("currentPassword")} required />
        <InputField label="Nova senha" type="password" autoComplete="new-password" hint="Mínimo de 10 caracteres." value={form.newPassword} onChange={(e) => setForm({ ...form, newPassword: e.target.value })} error={err?.fieldError("newPassword")} required />
        <div className="sm:col-span-2">
          <Button type="submit" loading={save.isPending}>
            Alterar senha
          </Button>
        </div>
      </form>
    </Card>
  );
}

function EmailCard({ me }: { me: Me }) {
  const [form, setForm] = useState({ newEmail: "", password: "" });
  const [sent, setSent] = useState(false);
  const save = useMutation({
    mutationFn: () => api("/profile/email", { method: "POST", body: form }),
    onSuccess: () => {
      setSent(true);
      setForm({ newEmail: "", password: "" });
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">Trocar e-mail</h2>
      <p className="mb-4 text-sm text-muted">Atual: {me.email}. Enviaremos um link de confirmação para o novo endereço.</p>
      {sent && (
        <div className="mb-4">
          <Alert tone="success">Link de confirmação enviado para o novo e-mail.</Alert>
        </div>
      )}
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          setSent(false);
          save.mutate();
        }}
      >
        <InputField label="Novo e-mail" type="email" autoComplete="email" value={form.newEmail} onChange={(e) => setForm({ ...form, newEmail: e.target.value })} error={err?.fieldError("newEmail")} required />
        <InputField label="Senha atual" type="password" autoComplete="current-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} error={err?.fieldError("password")} required />
        <div className="sm:col-span-2">
          <Button type="submit" variant="secondary" loading={save.isPending}>
            Enviar confirmação
          </Button>
        </div>
      </form>
    </Card>
  );
}

function NotificationPrefsCard() {
  const prefs = useNotificationPreferences();
  if (prefs.isPending) return <Loading />;
  if (prefs.isError) return <ErrorMessage error={prefs.error} />;
  return <NotificationPrefsForm initialDays={prefs.data.daysBefore} initialInApp={prefs.data.inAppEnabled} />;
}

function NotificationPrefsForm({ initialDays, initialInApp }: { initialDays: number[]; initialInApp: boolean }) {
  const [days, setDays] = useState(initialDays.join(", "));
  const [inApp, setInApp] = useState(initialInApp);
  const qc = useQueryClient();
  const toast = useToast();
  const save = useMutation({
    mutationFn: (daysBefore: number[]) => api("/notification-preferences", { method: "PATCH", body: { daysBefore, inAppEnabled: inApp } }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["notification-preferences"] });
      toast("Preferências salvas.");
    },
  });
  const err = save.error instanceof ApiError ? save.error : null;
  const [localError, setLocalError] = useState<string | null>(null);
  return (
    <Card>
      <h2 className="mb-4 text-lg font-semibold">Lembretes</h2>
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          const parsed = days.split(/[,;\s]+/).filter(Boolean).map(Number);
          if (parsed.some((n) => !Number.isInteger(n))) {
            setLocalError("Use números inteiros separados por vírgula.");
            return;
          }
          setLocalError(null);
          save.mutate(parsed);
        }}
      >
        <InputField label="Antecedência (dias)" value={days} onChange={(e) => setDays(e.target.value)} error={localError ?? err?.fieldError("daysBefore")} hint="Padrão: 7, 3, 1. Também avisamos no dia e quando atrasar." />
        <div className="flex flex-col gap-2 text-sm">
          <label className="flex items-center gap-2">
            <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={inApp} onChange={(e) => setInApp(e.target.checked)} />
            Notificações na central do aplicativo
          </label>
          <label className="flex items-center gap-2 text-muted">
            <input type="checkbox" className="h-4 w-4" disabled checked={false} readOnly />
            Alertas por e-mail (indisponível — fase 2)
          </label>
        </div>
        <div className="sm:col-span-2">
          <Button type="submit" loading={save.isPending}>
            Salvar lembretes
          </Button>
        </div>
      </form>
    </Card>
  );
}

function PrivacyCard() {
  const requests = usePrivacyRequests();
  const router = useRouter();
  const qc = useQueryClient();
  const toast = useToast();
  const [modal, setModal] = useState<"EXPORT" | "DELETE" | null>(null);
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const create = useMutation({
    mutationFn: () => api("/privacy/requests", { method: "POST", body: { type: modal, password, confirmation } }),
    onSuccess: () => {
      if (modal === "DELETE") {
        resetCsrf();
        qc.clear();
        router.replace("/login?excluida=1");
        return;
      }
      setModal(null);
      setPassword("");
      requests.refetch();
      toast("Exportação solicitada. O arquivo fica disponível aqui em instantes.");
    },
  });
  const err = create.error instanceof ApiError ? create.error : null;
  const statusLabel = { SOLICITADA: "Solicitada", PROCESSANDO: "Processando", CONCLUIDA: "Concluída", FALHA: "Falhou" };

  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">Privacidade e dados</h2>
      <p className="mb-4 text-sm text-muted">
        Exporte uma cópia dos seus dados ou exclua sua conta. Ambas exigem confirmar a senha. Veja a{" "}
        <Link href="/politica-de-privacidade" className="underline">
          política de privacidade
        </Link>
        .
      </p>
      <div className="flex flex-wrap gap-2">
        <Button variant="secondary" onClick={() => setModal("EXPORT")}>
          Exportar meus dados
        </Button>
        <Button variant="danger" onClick={() => setModal("DELETE")}>
          Excluir minha conta
        </Button>
      </div>
      {requests.data && requests.data.length > 0 && (
        <ul className="mt-4 divide-y divide-line rounded-lg border border-line text-sm">
          {requests.data.map((r) => (
            <li key={r.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2">
              <span>
                {r.type === "EXPORT" ? "Exportação" : "Exclusão"} · {statusLabel[r.status]} · {formatDateTime(r.requestedAt)}
              </span>
              {r.downloadAvailable && (
                <Button size="sm" variant="secondary" onClick={() => downloadFile(`/privacy/requests/${r.id}/download`, "centralpay-dados.json").catch((e) => toast(errorText(e), "danger"))}>
                  Baixar (expira {formatDateTime(r.resultExpiresAt)})
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
      <Modal
        open={modal !== null}
        onClose={() => {
          setModal(null);
          create.reset();
        }}
        title={modal === "DELETE" ? "Excluir conta definitivamente" : "Exportar meus dados"}
        footer={
          <>
            <Button variant="secondary" onClick={() => setModal(null)}>
              Cancelar
            </Button>
            <Button variant={modal === "DELETE" ? "danger" : "primary"} onClick={() => create.mutate()} loading={create.isPending}>
              {modal === "DELETE" ? "Excluir conta" : "Solicitar exportação"}
            </Button>
          </>
        }
      >
        <form
          className="flex flex-col gap-4 text-sm"
          onSubmit={(e) => {
            e.preventDefault();
            create.mutate();
          }}
        >
          {modal === "DELETE" ? (
            <Alert tone="danger">Todos os seus dados, documentos e a conta serão removidos e não poderão ser recuperados. A sessão será encerrada imediatamente.</Alert>
          ) : (
            <p>Geraremos um arquivo JSON com seus dados. Códigos de pagamento aparecem mascarados. O arquivo expira em 7 dias.</p>
          )}
          {err && Object.keys(err.fieldErrors).length === 0 && <Alert tone="danger">{err.message}</Alert>}
          <InputField label="Senha atual" type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} error={err?.fieldError("password")} required />
          {modal === "DELETE" && (
            <InputField label='Digite "EXCLUIR" para confirmar' value={confirmation} onChange={(e) => setConfirmation(e.target.value)} error={err?.fieldError("confirmation")} required autoComplete="off" />
          )}
        </form>
      </Modal>
    </Card>
  );
}
