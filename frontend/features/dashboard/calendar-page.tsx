"use client";

import Link from "next/link";
import { useState } from "react";
import { useFilters } from "@/components/providers";
import { Card, ErrorMessage, Loading, PageHeader, StateBadge, cx } from "@/components/ui";
import { formatDate, formatMoney, formatMonth } from "@/lib/format";
import { useCalendar } from "@/lib/queries";
import type { CalendarDay } from "@/lib/types";

const WEEKDAYS = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

/** Calendário mensal de vencimentos (RF-063). */
export function CalendarPage() {
  const { month, residenceId } = useFilters();
  const calendar = useCalendar({ month, residenceId: residenceId || undefined });
  const [selected, setSelected] = useState<string | null>(null);

  if (calendar.isPending) return <Loading />;
  if (calendar.isError) return <ErrorMessage error={calendar.error} onRetry={() => calendar.refetch()} />;

  const data = calendar.data;
  const [y, m] = data.month.split("-").map(Number) as [number, number];
  const firstWeekday = new Date(Date.UTC(y, m - 1, 1)).getUTCDay();
  const daysInMonth = new Date(Date.UTC(y, m, 0)).getUTCDate();
  const byDate = new Map<string, CalendarDay>(data.days.map((d) => [d.date, d]));
  const cells: (string | null)[] = [
    ...Array.from({ length: firstWeekday }, () => null),
    ...Array.from({ length: daysInMonth }, (_, i) => `${data.month}-${String(i + 1).padStart(2, "0")}`),
  ];
  const selectedDay = selected ? byDate.get(selected) : undefined;

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Calendário" description={`Vencimentos de ${formatMonth(data.month)} (contas abertas, quitadas e previsões).`} />
      <div className="grid gap-5 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <div className="grid grid-cols-7 gap-1 text-center text-xs font-semibold text-muted" aria-hidden="true">
            {WEEKDAYS.map((w) => (
              <div key={w} className="py-1">
                {w}
              </div>
            ))}
          </div>
          <div className="grid grid-cols-7 gap-1" role="group" aria-label={`Calendário de ${formatMonth(data.month)}`}>
            {cells.map((date, idx) => {
              if (!date) return <div key={`empty-${idx}`} aria-hidden="true" />;
              const day = byDate.get(date);
              const overdue = day?.items.some((i) => i.dueStatus === "ATRASADA");
              const isToday = date === data.today;
              const count = day?.items.length ?? 0;
              return (
                <button
                  key={date}
                  type="button"
                  aria-pressed={selected === date}
                  onClick={() => setSelected(date)}
                  className={cx(
                    "flex min-h-14 flex-col items-start rounded-lg border p-1.5 text-left text-xs sm:min-h-20",
                    selected === date ? "border-brand-600 ring-2 ring-brand-200" : "border-line",
                    count > 0 ? "bg-white hover:bg-brand-50" : "bg-canvas/60 hover:bg-canvas",
                  )}
                >
                  <span className={cx("font-semibold", isToday && "rounded-full bg-brand-600 px-1.5 text-white")}>{Number(date.slice(8))}</span>
                  <span className="sr-only">
                    {` — ${formatDate(date)}${isToday ? ", hoje" : ""}: ${count} conta(s)${count > 0 ? `, ${formatMoney(day!.total)}` : ""}${overdue ? ", com atraso" : ""}`}
                  </span>
                  {count > 0 && (
                    <span className={cx("mt-auto hidden w-full truncate sm:block", overdue ? "font-semibold text-danger" : "text-muted")} aria-hidden="true">
                      {count} · {formatMoney(day!.total)}
                    </span>
                  )}
                  {count > 0 && <span className={cx("mt-auto h-1.5 w-1.5 rounded-full sm:hidden", overdue ? "bg-danger" : "bg-brand-500")} aria-hidden="true" />}
                </button>
              );
            })}
          </div>
        </Card>
        <Card className="h-fit">
          <h2 className="mb-3 text-lg font-semibold">{selected ? formatDate(selected) : "Selecione um dia"}</h2>
          {!selected ? (
            <p className="text-sm text-muted">Toque em uma data para ver as contas que vencem nela.</p>
          ) : !selectedDay ? (
            <p className="text-sm text-muted">Nenhuma conta vence nesta data.</p>
          ) : (
            <ul className="flex flex-col gap-2">
              {selectedDay.items.map((i) => (
                <li key={i.id}>
                  <Link href={`/app/contas/${i.id}`} className="block rounded-lg border border-line p-3 text-sm hover:bg-canvas">
                    <span className="flex items-start justify-between gap-2">
                      <span className="font-medium">{i.supplierName ?? i.description}</span>
                      <span className="tabular font-semibold">{formatMoney(i.amount)}</span>
                    </span>
                    <span className="mt-1 block">
                      <StateBadge state={i.state} dueStatus={i.dueStatus} />
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  );
}
