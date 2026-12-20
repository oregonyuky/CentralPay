"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { Bar, BarChart, CartesianGrid, Cell, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useFilters } from "@/components/providers";
import { ButtonLink, Card, EmptyState, ErrorMessage, Loading, PageHeader, cx } from "@/components/ui";
import { dueStatusLabels, formatDate, formatMoney, formatMonth, formatMonthShort, formatMonthTitle } from "@/lib/format";
import { useDashboard } from "@/lib/queries";
import type { DueItem } from "@/lib/types";

const brl = (v: number) => formatMoney(v.toFixed(2));

/** Painel do mês (RF-060..062, RN-09). */
export function DashboardPage() {
  const { month, residenceId, setMonth } = useFilters();
  const router = useRouter();
  const dashboard = useDashboard({ month, residenceId: residenceId || undefined });

  if (dashboard.isPending) return <Loading />;
  if (dashboard.isError) return <ErrorMessage error={dashboard.error} onRetry={() => dashboard.refetch()} />;
  const d = dashboard.data;
  const empty = d.effectiveCount === 0 && d.forecasts.count === 0 && d.overdue.length === 0;

  const categoryData = d.byCategory.map((c) => ({ ...c, value: Number(c.total) }));
  const evolutionData = d.evolution.map((e) => ({ month: e.month, label: formatMonthShort(e.month), pago: Number(e.paid), pendente: Number(e.pending) }));

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        title="Painel"
        description={`Competência de ${formatMonth(d.month)}`}
        actions={
          <>
            <ButtonLink href="/app/importacoes" variant="secondary">
              Importar documento
            </ButtonLink>
            <ButtonLink href="/app/contas/nova">Nova conta</ButtonLink>
          </>
        }
      />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Stat label="Total do mês" value={formatMoney(d.total)} sub={`${d.effectiveCount} conta(s) efetiva(s)`} href="/app/contas" />
        <Stat label="Pago" value={formatMoney(d.paid)} sub={Number(d.paidConfirmed) > 0 ? `Informado ${formatMoney(d.paidInformed)} · confirmado ${formatMoney(d.paidConfirmed)}` : "Pagamentos informados por você"} tone="brand" href="/app/contas?state=QUITADA_INFORMADA,QUITADA_CONFIRMADA" />
        <Stat label="A pagar" value={formatMoney(d.pending)} sub={`${d.openCount} conta(s) em aberto`} tone="warn" href="/app/contas?state=ABERTA" />
        <Stat
          label="Vencidas"
          value={String(d.overdueCount)}
          sub={d.dueTodayCount > 0 ? `${d.dueTodayCount} vence(m) hoje` : "Em todas as competências"}
          tone={d.overdueCount > 0 ? "danger" : undefined}
          href="/app/contas?dueStatus=ATRASADA&todos=1"
        />
      </div>

      {empty && (
        <EmptyState
          title="Nenhuma conta neste mês"
          description="Cadastre suas contas manualmente, importe um PDF ou crie recorrências para gerar previsões automaticamente."
          action={
            <span className="flex flex-wrap justify-center gap-2">
              <ButtonLink href="/app/contas/nova">Nova conta</ButtonLink>
              <ButtonLink href="/app/recorrencias" variant="secondary">
                Criar recorrência
              </ButtonLink>
            </span>
          }
        />
      )}

      {(d.forecasts.count > 0 || d.forecasts.drafts > 0) && (
        <Card className="border-blue-200 bg-info-50">
          <h2 className="text-sm font-semibold text-info">Fora dos totais</h2>
          <p className="mt-1 text-sm text-info">
            {d.forecasts.count > 0 && (
              <>
                <Link href="/app/contas?view=previsoes" className="font-semibold underline">
                  {d.forecasts.count} previsão(ões)
                </Link>{" "}
                aguardando revisão ({formatMoney(d.forecasts.knownTotal)} conhecidos{d.forecasts.withoutAmount > 0 ? `, ${d.forecasts.withoutAmount} sem valor` : ""}).{" "}
              </>
            )}
            {d.forecasts.drafts > 0 && (
              <>
                <Link href="/app/contas?view=rascunhos" className="font-semibold underline">
                  {d.forecasts.drafts} rascunho(s)
                </Link>{" "}
                não confirmado(s).
              </>
            )}
          </p>
        </Card>
      )}

      <div className="grid gap-5 lg:grid-cols-2">
        <Card>
          <h2 className="mb-3 text-lg font-semibold">Vencimentos próximos (7 dias)</h2>
          <DueList items={d.upcoming} empty="Nenhuma conta em aberto vence nos próximos 7 dias." />
        </Card>
        <Card>
          <h2 className="mb-3 text-lg font-semibold">Em atraso</h2>
          <DueList items={d.overdue} empty="Nenhuma conta em atraso. 🎉" danger />
        </Card>
      </div>

      <div className="grid gap-5 lg:grid-cols-2">
        <Card>
          <h2 className="mb-3 text-lg font-semibold">Por categoria</h2>
          {categoryData.length === 0 ? (
            <p className="text-sm text-muted">Sem contas efetivas nesta competência.</p>
          ) : (
            <>
              <div className="h-64" aria-hidden="true">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart accessibilityLayer={false} data={categoryData} layout="vertical" margin={{ left: 8, right: 16 }}>
                    <CartesianGrid horizontal={false} stroke="#e5ebe8" />
                    <XAxis type="number" tickFormatter={(v: number) => brl(v)} tick={{ fontSize: 11 }} />
                    <YAxis type="category" dataKey="name" width={100} tick={{ fontSize: 12 }} />
                    <Tooltip formatter={(v) => brl(Number(v))} />
                    <Bar
                      dataKey="value"
                      name="Total"
                      radius={[0, 4, 4, 0]}
                      cursor="pointer"
                      onClick={(entry: { payload?: { categoryId?: string | null } }) => {
                        const id = entry?.payload?.categoryId;
                        if (id) router.push(`/app/contas?categoryId=${id}`);
                      }}
                    >
                      {categoryData.map((c) => (
                        <Cell key={c.categoryId ?? c.name} fill={c.color ?? "#1f8a70"} />
                      ))}
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>
              <table className="mt-3 w-full text-sm">
                <caption className="sr-only">Total por categoria</caption>
                <tbody className="divide-y divide-line">
                  {d.byCategory.map((c) => (
                    <tr key={c.categoryId ?? c.name}>
                      <th scope="row" className="py-1.5 text-left font-normal">
                        {c.categoryId ? (
                          <Link href={`/app/contas?categoryId=${c.categoryId}`} className="underline-offset-2 hover:underline">
                            {c.name}
                          </Link>
                        ) : (
                          c.name
                        )}
                      </th>
                      <td className="tabular py-1.5 text-right">{formatMoney(c.total)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
        </Card>
        <Card>
          <h2 className="mb-3 text-lg font-semibold">Últimos seis meses</h2>
          <div className="h-64" aria-hidden="true">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart accessibilityLayer={false} data={evolutionData} margin={{ left: 8, right: 8 }}>
                <CartesianGrid vertical={false} stroke="#e5ebe8" />
                <XAxis dataKey="label" tick={{ fontSize: 12 }} />
                <YAxis tickFormatter={(v: number) => brl(v)} tick={{ fontSize: 11 }} width={80} />
                <Tooltip formatter={(v) => brl(Number(v))} />
                <Legend />
                <Bar
                  dataKey="pago"
                  name="Pago"
                  stackId="a"
                  fill="#176B57"
                  cursor="pointer"
                  onClick={(entry: { payload?: { month?: string } }) => entry?.payload?.month && setMonth(entry.payload.month)}
                />
                <Bar
                  dataKey="pendente"
                  name="A pagar"
                  stackId="a"
                  fill="#e0a526"
                  radius={[4, 4, 0, 0]}
                  cursor="pointer"
                  onClick={(entry: { payload?: { month?: string } }) => entry?.payload?.month && setMonth(entry.payload.month)}
                />
              </BarChart>
            </ResponsiveContainer>
          </div>
          <table className="mt-3 w-full text-sm">
            <caption className="sr-only">Evolução mensal</caption>
            <thead className="text-xs text-muted">
              <tr>
                <th scope="col" className="text-left font-medium">
                  Mês
                </th>
                <th scope="col" className="text-right font-medium">
                  Total
                </th>
                <th scope="col" className="text-right font-medium">
                  Pago
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {d.evolution.map((e) => (
                <tr key={e.month}>
                  <th scope="row" className="py-1 text-left font-normal">
                    <button type="button" onClick={() => setMonth(e.month)} className="underline-offset-2 hover:underline">
                      {formatMonthShort(e.month)}
                      <span className="sr-only"> ({formatMonthTitle(e.month)})</span>
                    </button>
                  </th>
                  <td className="tabular py-1 pl-3 text-right">{formatMoney(e.total)}</td>
                  <td className="tabular py-1 pl-3 text-right">{formatMoney(e.paid)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      </div>
    </div>
  );
}

function Stat({ label, value, sub, tone, href }: { label: string; value: string; sub?: string; tone?: "brand" | "warn" | "danger"; href: string }) {
  return (
    <Link href={href} className="block rounded-xl border border-line bg-white p-3 shadow-sm transition-colors hover:border-brand-200 sm:p-4">
      <p className="text-sm font-medium text-muted">{label}</p>
      <p className={cx("tabular mt-1 text-xl font-semibold sm:text-2xl", tone === "brand" && "text-brand-700", tone === "warn" && "text-warn", tone === "danger" && "text-danger")}>{value}</p>
      {sub && <p className="mt-1 text-xs text-muted">{sub}</p>}
    </Link>
  );
}

function DueList({ items, empty, danger }: { items: DueItem[]; empty: string; danger?: boolean }) {
  if (items.length === 0) return <p className="text-sm text-muted">{empty}</p>;
  return (
    <ul className="divide-y divide-line">
      {items.map((i) => (
        <li key={i.id}>
          <Link href={`/app/contas/${i.id}`} className="flex items-center justify-between gap-3 py-2.5 text-sm hover:bg-canvas">
            <span className="min-w-0">
              <span className="block truncate font-medium">{i.supplierName ?? i.description}</span>
              <span className={cx("text-xs", danger ? "font-medium text-danger" : "text-muted")}>
                {formatDate(i.dueDate)} · {dueStatusLabels[i.dueStatus]}
              </span>
            </span>
            <span className="tabular shrink-0 font-semibold">{formatMoney(i.amount)}</span>
          </Link>
        </li>
      ))}
    </ul>
  );
}
