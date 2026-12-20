"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useMemo, useState } from "react";
import { useFilters } from "@/components/providers";
import { Button, ButtonLink, Card, EmptyState, ErrorMessage, InputField, Loading, PageHeader, Pagination, SelectField, StateBadge, cx, useToast } from "@/components/ui";
import { ApiError, downloadFile, qs } from "@/lib/api";
import { formatDate, formatMoney, formatMonth, formatMonthTitle, sourceLabels, sumMoney } from "@/lib/format";
import { useCategories, useInvoices, useSuppliers } from "@/lib/queries";
import type { InvoiceListItem } from "@/lib/types";

const views = [
  { value: "efetivas", label: "Efetivas" },
  { value: "rascunhos", label: "Rascunhos" },
  { value: "previsoes", label: "Previsões" },
  { value: "canceladas", label: "Canceladas" },
  { value: "todas", label: "Todas" },
];

/** Lista de contas (RF-017) com filtros, paginação no servidor, seleção e resumo (RF-049). */
export function InvoiceListPage() {
  const params = useSearchParams();
  const router = useRouter();
  const toast = useToast();
  const { month, residenceId } = useFilters();
  const categories = useCategories(true);
  const suppliers = useSuppliers(true);

  const view = params.get("view") ?? "efetivas";
  const [allMonths, setAllMonths] = useState(params.get("todos") === "1" || params.get("dueStatus") === "ATRASADA");
  const [search, setSearch] = useState(params.get("q") ?? "");
  const [appliedSearch, setAppliedSearch] = useState(search);
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<Map<string, InvoiceListItem>>(new Map());
  const [showFilters, setShowFilters] = useState(false);

  const filters = {
    view,
    month: allMonths ? undefined : month,
    residenceId: residenceId || undefined,
    categoryId: params.get("categoryId") ?? undefined,
    supplierId: params.get("supplierId") ?? undefined,
    state: params.get("state") ?? undefined,
    dueStatus: params.get("dueStatus") ?? undefined,
    source: params.get("source") ?? undefined,
    sort: params.get("sort") ?? "dueDate",
    direction: params.get("direction") ?? "asc",
    q: appliedSearch || undefined,
  };
  const invoices = useInvoices({ ...filters, page, pageSize: 20 });

  function setParam(key: string, value: string | undefined) {
    const next = new URLSearchParams(params.toString());
    if (value) next.set(key, value);
    else next.delete(key);
    setPage(1);
    router.replace(`/app/contas?${next.toString()}`);
  }

  const selectedItems = useMemo(() => [...selected.values()], [selected]);
  const selectedTotal = sumMoney(selectedItems.map((i) => i.amount));

  function toggle(item: InvoiceListItem) {
    setSelected((prev) => {
      const next = new Map(prev);
      if (next.has(item.id)) next.delete(item.id);
      else next.set(item.id, item);
      return next;
    });
  }

  async function exportCsv() {
    try {
      await downloadFile(`/reports/invoices.csv${qs(filters)}`, "faturas.csv");
    } catch (e) {
      toast(e instanceof ApiError ? e.message : "Não foi possível exportar.", "danger");
    }
  }

  const hasFilters = Boolean(filters.categoryId || filters.supplierId || filters.state || filters.dueStatus || filters.source || appliedSearch);

  return (
    <div>
      <PageHeader
        title="Contas"
        description={allMonths ? "Todas as competências" : `Competência: ${formatMonth(month)}`}
        actions={
          <>
            <Button variant="secondary" onClick={exportCsv}>
              Exportar CSV
            </Button>
            <ButtonLink href="/app/contas/nova">Nova conta</ButtonLink>
          </>
        }
      />

      <div role="tablist" aria-label="Situação" className="mb-4 flex flex-wrap gap-1 rounded-lg border border-line bg-white p-1">
        {views.map((v) => (
          <button
            key={v.value}
            role="tab"
            type="button"
            aria-selected={view === v.value}
            onClick={() => setParam("view", v.value === "efetivas" ? undefined : v.value)}
            className={cx("rounded-md px-3 py-1.5 text-sm font-medium", view === v.value ? "bg-brand-600 text-white" : "text-ink hover:bg-canvas")}
          >
            {v.label}
          </button>
        ))}
      </div>

      <Button variant="secondary" size="sm" className="mb-3 md:hidden" aria-expanded={showFilters} aria-controls="filtros-contas" onClick={() => setShowFilters((v) => !v)}>
        {showFilters ? "Ocultar filtros" : "Filtros e ordenação"}
      </Button>
      <Card className={cx("mb-4", !showFilters && "hidden md:block")}>
        <form
          id="filtros-contas"
          className="grid gap-3 sm:grid-cols-2 lg:grid-cols-6"
          onSubmit={(e) => {
            e.preventDefault();
            setPage(1);
            setAppliedSearch(search.trim());
          }}
        >
          <InputField label="Buscar" type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Descrição ou fornecedor" className="lg:col-span-2" />
          <SelectField
            label="Categoria"
            value={filters.categoryId ?? ""}
            onChange={(e) => setParam("categoryId", e.target.value || undefined)}
            options={(categories.data ?? []).map((c) => ({ value: c.id, label: c.name }))}
            placeholder="Todas"
          />
          <SelectField
            label="Fornecedor"
            value={filters.supplierId ?? ""}
            onChange={(e) => setParam("supplierId", e.target.value || undefined)}
            options={(suppliers.data ?? []).map((s) => ({ value: s.id, label: s.name }))}
            placeholder="Todos"
          />
          <SelectField
            label="Vencimento"
            value={filters.dueStatus ?? ""}
            onChange={(e) => setParam("dueStatus", e.target.value || undefined)}
            options={[
              { value: "ATRASADA", label: "Atrasadas" },
              { value: "VENCE_HOJE", label: "Vencem hoje" },
              { value: "EM_DIA", label: "Em dia" },
            ]}
            placeholder="Qualquer"
          />
          <SelectField
            label="Ordenar por"
            value={`${filters.sort}:${filters.direction}`}
            onChange={(e) => {
              const [sort, direction] = e.target.value.split(":");
              const next = new URLSearchParams(params.toString());
              next.set("sort", sort ?? "dueDate");
              next.set("direction", direction ?? "asc");
              router.replace(`/app/contas?${next.toString()}`);
            }}
            options={[
              { value: "dueDate:asc", label: "Vencimento (mais próximo)" },
              { value: "dueDate:desc", label: "Vencimento (mais distante)" },
              { value: "amount:desc", label: "Maior valor" },
              { value: "amount:asc", label: "Menor valor" },
              { value: "createdAt:desc", label: "Mais recentes" },
            ]}
          />
          <div className="flex flex-wrap items-center gap-4 sm:col-span-2 lg:col-span-6">
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={allMonths} onChange={(e) => (setAllMonths(e.target.checked), setPage(1))} />
              Todas as competências
            </label>
            <SelectField
              label="Origem"
              className="w-40"
              value={filters.source ?? ""}
              onChange={(e) => setParam("source", e.target.value || undefined)}
              options={Object.entries(sourceLabels).map(([value, label]) => ({ value, label }))}
              placeholder="Todas"
            />
            <Button type="submit" variant="secondary" size="sm">
              Aplicar busca
            </Button>
            {hasFilters && (
              <Button
                variant="ghost"
                size="sm"
                onClick={() => {
                  setSearch("");
                  setAppliedSearch("");
                  router.replace(view === "efetivas" ? "/app/contas" : `/app/contas?view=${view}`);
                }}
              >
                Limpar filtros
              </Button>
            )}
          </div>
        </form>
      </Card>

      {selectedItems.length > 0 && (
        <div className="sticky top-16 z-10 mb-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-brand-200 bg-brand-50 px-4 py-3 text-sm" aria-live="polite">
          <span>
            <strong>{selectedItems.length}</strong> selecionada(s) · total <strong className="tabular">{formatMoney(selectedTotal)}</strong> · vencimentos{" "}
            {[...new Set(selectedItems.map((i) => formatDate(i.dueDate)))].slice(0, 4).join(", ")}
          </span>
          <span className="flex items-center gap-2">
            <span className="text-xs text-muted">Cada cobrança é paga e registrada individualmente.</span>
            <Button variant="secondary" size="sm" onClick={() => setSelected(new Map())}>
              Limpar seleção
            </Button>
          </span>
        </div>
      )}

      {invoices.isPending ? (
        <Loading />
      ) : invoices.isError ? (
        <ErrorMessage error={invoices.error} onRetry={() => invoices.refetch()} />
      ) : invoices.data.items.length === 0 ? (
        <EmptyState
          title="Nenhuma conta encontrada"
          description={hasFilters ? "Ajuste os filtros ou a competência." : "Cadastre sua primeira conta deste mês ou importe um documento."}
          action={
            <span className="flex flex-wrap justify-center gap-2">
              <ButtonLink href="/app/contas/nova">Nova conta</ButtonLink>
              <ButtonLink href="/app/importacoes" variant="secondary">
                Importar documento
              </ButtonLink>
            </span>
          }
        />
      ) : (
        <>
          <p className="mb-2 text-sm text-muted">{invoices.data.totalItems} conta(s)</p>
          {/* Desktop: tabela */}
          <div className="relative hidden overflow-x-auto rounded-xl border border-line bg-white md:block">
            <table className="w-full text-sm">
              <caption className="sr-only">Lista de contas</caption>
              <thead className="bg-canvas text-left text-xs uppercase tracking-wide text-muted">
                <tr>
                  <th scope="col" className="w-10 px-3 py-3">
                    <span className="sr-only">Selecionar</span>
                  </th>
                  <th scope="col" className="px-3 py-3">Fornecedor</th>
                  <th scope="col" className="hidden px-3 py-3 xl:table-cell">Categoria</th>
                  <th scope="col" className="hidden px-3 py-3 xl:table-cell">Competência</th>
                  <th scope="col" className="px-3 py-3">Vencimento</th>
                  <th scope="col" className="px-3 py-3 text-right">Valor</th>
                  <th scope="col" className="px-3 py-3">Situação</th>
                  <th scope="col" className="px-3 py-3">
                    <span className="sr-only">Ações</span>
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-line">
                {invoices.data.items.map((i) => (
                  <tr key={i.id} className={cx(i.dueStatus === "ATRASADA" && "bg-danger-50/50")}>
                    <td className="px-3 py-3">
                      <input type="checkbox" className="h-4 w-4 accent-brand-600" checked={selected.has(i.id)} onChange={() => toggle(i)} aria-label={`Selecionar ${i.description}`} />
                    </td>
                    <td className="px-3 py-3">
                      <span className="font-medium">{i.supplierName ?? "—"}</span>
                      <span className="block max-w-56 truncate text-xs text-muted">{i.description}</span>
                    </td>
                    <td className="hidden px-3 py-3 xl:table-cell">
                      <span className="flex items-center gap-2">
                        <span className="h-2.5 w-2.5 rounded-full" style={{ background: i.categoryColor ?? "#cbd5d1" }} aria-hidden="true" />
                        {i.categoryName ?? "—"}
                      </span>
                    </td>
                    <td className="hidden px-3 py-3 xl:table-cell">{formatMonthTitle(i.competence)}</td>
                    <td className="tabular px-3 py-3">
                      {formatDate(i.dueDate)}
                      {/* Abaixo de 1280 px as colunas de categoria e competência saem; a competência vem aqui. */}
                      <span className="block text-xs text-muted xl:hidden">{formatMonthTitle(i.competence)}</span>
                    </td>
                    <td className="tabular px-3 py-3 text-right font-semibold">{formatMoney(i.amount)}</td>
                    <td className="px-3 py-3">
                      <StateBadge state={i.state} dueStatus={i.dueStatus} />
                    </td>
                    <td className="px-3 py-3 text-right">
                      <Link href={`/app/contas/${i.id}`} className="font-medium text-brand-700 underline">
                        Detalhes
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {/* Celular: cartões */}
          <ul className="flex flex-col gap-3 md:hidden">
            {invoices.data.items.map((i) => (
              <li key={i.id}>
                <Card as="article" className={cx("p-4", i.dueStatus === "ATRASADA" && "border-red-200")}>
                  <div className="flex items-start gap-3">
                    <input type="checkbox" className="mt-1 h-4 w-4 accent-brand-600" checked={selected.has(i.id)} onChange={() => toggle(i)} aria-label={`Selecionar ${i.description}`} />
                    <div className="min-w-0 flex-1">
                      <div className="flex items-start justify-between gap-2">
                        <Link href={`/app/contas/${i.id}`} className="font-semibold text-ink underline-offset-2 hover:underline">
                          {i.supplierName ?? i.description}
                        </Link>
                        <span className="tabular font-semibold">{formatMoney(i.amount)}</span>
                      </div>
                      <p className="truncate text-xs text-muted">{i.description}</p>
                      <div className="mt-2 flex flex-wrap items-center gap-2 text-xs text-muted">
                        <span>Vence {formatDate(i.dueDate)}</span>
                        <span>·</span>
                        <span>{i.categoryName ?? "Sem categoria"}</span>
                        <StateBadge state={i.state} dueStatus={i.dueStatus} />
                      </div>
                    </div>
                  </div>
                </Card>
              </li>
            ))}
          </ul>
          <Pagination page={invoices.data.page} totalPages={invoices.data.totalPages} onChange={setPage} />
        </>
      )}
    </div>
  );
}
