"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { api, resetCsrf } from "@/lib/api";
import { addMonths, currentMonth, formatMonthTitle } from "@/lib/format";
import { useMe, useNotifications, useResidences } from "@/lib/queries";
import { FilterProvider, useFilters } from "./providers";
import { Button, Loading, cx } from "./ui";

const nav = [
  { href: "/app/dashboard", label: "Painel" },
  { href: "/app/contas", label: "Contas" },
  { href: "/app/calendario", label: "Calendário" },
  { href: "/app/recorrencias", label: "Recorrências" },
  { href: "/app/importacoes", label: "Importações" },
  { href: "/app/fornecedores", label: "Fornecedores" },
  { href: "/app/categorias", label: "Categorias" },
  { href: "/app/residencias", label: "Residências" },
  { href: "/app/relatorios", label: "Relatórios" },
  { href: "/app/notificacoes", label: "Notificações" },
  { href: "/app/integracoes", label: "Integrações" },
  { href: "/app/configuracoes", label: "Configurações" },
];

export function AppShell({ children }: { children: ReactNode }) {
  const me = useMe();
  const router = useRouter();
  const pathname = usePathname();

  useEffect(() => {
    if (me.isError) router.replace(`/login?next=${encodeURIComponent(pathname)}`);
  }, [me.isError, router, pathname]);

  if (me.isPending || me.isError) {
    return (
      <div className="flex min-h-screen items-center justify-center">
        <Loading label="Verificando sessão…" />
      </div>
    );
  }

  return (
    <FilterProvider>
      <ShellLayout name={me.data.name}>{children}</ShellLayout>
    </FilterProvider>
  );
}

function ShellLayout({ name, children }: { name: string; children: ReactNode }) {
  const pathname = usePathname();
  const [menuOpen, setMenuOpen] = useState(false);
  const notifications = useNotifications({ unreadOnly: true, pageSize: 1 });
  const unread = notifications.data?.unreadCount ?? 0;

  // Fecha o menu móvel ao navegar.
  const [lastPath, setLastPath] = useState(pathname);
  if (lastPath !== pathname) {
    setLastPath(pathname);
    setMenuOpen(false);
  }

  return (
    <div className="min-h-screen lg:flex">
      <a href="#conteudo" className="sr-only-focusable fixed left-2 top-2 z-50 rounded bg-white px-3 py-2 text-sm font-medium">
        Pular para o conteúdo
      </a>

      <aside
        className={cx(
          "fixed inset-y-0 left-0 z-40 w-64 transform border-r border-line bg-white transition-transform lg:static lg:translate-x-0",
          menuOpen ? "translate-x-0" : "-translate-x-full",
        )}
        aria-label="Navegação principal"
      >
        <div className="flex h-16 items-center gap-2 border-b border-line px-5">
          <Logo />
          <span className="text-lg font-semibold text-brand-700">CentralPay</span>
        </div>
        <nav className="flex flex-col gap-0.5 p-3">
          {nav.map((item) => {
            const active = pathname === item.href || pathname.startsWith(item.href + "/");
            return (
              <Link
                key={item.href}
                href={item.href}
                aria-current={active ? "page" : undefined}
                className={cx(
                  "flex items-center justify-between rounded-lg px-3 py-2 text-sm font-medium",
                  active ? "bg-brand-50 text-brand-700" : "text-ink hover:bg-canvas",
                )}
              >
                {item.label}
                {item.href === "/app/notificacoes" && unread > 0 && (
                  <span className="rounded-full bg-danger px-2 text-xs font-semibold text-white">
                    {unread}
                    <span className="sr-only"> não lidas</span>
                  </span>
                )}
              </Link>
            );
          })}
        </nav>
        <p className="mx-5 mt-4 rounded-lg bg-canvas p-3 text-xs text-muted">
          A CentralPay organiza contas e registra pagamentos informados por você. Nenhum dinheiro é movimentado pela aplicação.
        </p>
      </aside>
      {menuOpen && <button type="button" aria-label="Fechar menu" className="fixed inset-0 z-30 bg-black/30 lg:hidden" onClick={() => setMenuOpen(false)} />}

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 border-b border-line bg-white/95 backdrop-blur">
          <div className="flex min-h-16 flex-wrap items-center gap-2 px-4 py-2 sm:px-6">
            <button
              type="button"
              className="rounded-lg border border-line px-3 py-2 text-sm lg:hidden"
              aria-expanded={menuOpen}
              aria-label="Abrir menu"
              onClick={() => setMenuOpen((v) => !v)}
            >
              ☰
            </button>
            <MonthSelector />
            <ResidenceSelector />
            <div className="ml-auto flex items-center gap-2">
              <Link href="/app/notificacoes" className="relative rounded-lg px-2 py-2 text-sm hover:bg-canvas" aria-label={`Notificações: ${unread} não lidas`}>
                <span aria-hidden="true">🔔</span>
                {unread > 0 && <span className="absolute right-0 top-0 h-2.5 w-2.5 rounded-full bg-danger" aria-hidden="true" />}
              </Link>
              <ProfileMenu name={name} />
            </div>
          </div>
        </header>
        <main id="conteudo" className="mx-auto w-full max-w-7xl flex-1 px-4 py-6 sm:px-6">
          {children}
        </main>
      </div>
    </div>
  );
}

function MonthSelector() {
  const { month, setMonth } = useFilters();
  return (
    <div className="flex items-center gap-1" role="group" aria-label="Competência">
      <Button variant="ghost" size="sm" onClick={() => setMonth(addMonths(month, -1))} aria-label="Mês anterior">
        ‹
      </Button>
      <span className="min-w-36 text-center text-sm font-semibold" aria-live="polite">
        {formatMonthTitle(month)}
      </span>
      <Button variant="ghost" size="sm" onClick={() => setMonth(addMonths(month, 1))} aria-label="Próximo mês">
        ›
      </Button>
      {month !== currentMonth() && (
        <Button variant="ghost" size="sm" onClick={() => setMonth(currentMonth())}>
          Hoje
        </Button>
      )}
    </div>
  );
}

function ResidenceSelector() {
  const { residenceId, setResidenceId } = useFilters();
  const residences = useResidences();
  if (!residences.data || residences.data.length === 0) return null;
  return (
    <label className="flex items-center gap-2 text-sm">
      <span className="sr-only">Residência</span>
      <select value={residenceId} onChange={(e) => setResidenceId(e.target.value)} className="rounded-lg border border-line bg-white px-2 py-1.5 text-sm">
        <option value="">Todas as residências</option>
        {residences.data.map((r) => (
          <option key={r.id} value={r.id}>
            {r.name}
          </option>
        ))}
      </select>
    </label>
  );
}

function ProfileMenu({ name }: { name: string }) {
  const queryClient = useQueryClient();
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  async function logout() {
    setBusy(true);
    try {
      await api("/auth/logout", { method: "POST" });
    } finally {
      resetCsrf();
      queryClient.clear();
      try {
        sessionStorage.clear();
      } catch {
        // ignora
      }
      router.replace("/login");
    }
  }
  return (
    <details className="relative">
      <summary className="flex cursor-pointer list-none items-center gap-2 rounded-lg px-2 py-1.5 text-sm hover:bg-canvas">
        <span className="flex h-8 w-8 items-center justify-center rounded-full bg-brand-600 text-sm font-semibold text-white" aria-hidden="true">
          {name.trim().charAt(0).toUpperCase()}
        </span>
        <span className="sr-only">Menu da conta de </span>
        <span className="sr-only max-w-32 truncate sm:not-sr-only sm:inline">{name}</span>
      </summary>
      <div className="absolute right-0 mt-1 w-48 rounded-lg border border-line bg-white p-1 shadow-lg">
        <Link href="/app/configuracoes" className="block rounded px-3 py-2 text-sm hover:bg-canvas">
          Configurações
        </Link>
        <button type="button" onClick={logout} disabled={busy} className="block w-full rounded px-3 py-2 text-left text-sm text-danger hover:bg-danger-50">
          Sair
        </button>
      </div>
    </details>
  );
}

export function Logo() {
  return (
    <svg width="28" height="28" viewBox="0 0 32 32" aria-hidden="true">
      <rect width="32" height="32" rx="8" fill="#176B57" />
      <path d="M9 11h14M9 16h9M9 21h6" stroke="white" strokeWidth="2.5" strokeLinecap="round" />
      <circle cx="23" cy="21" r="3" fill="#a9d8c8" />
    </svg>
  );
}
