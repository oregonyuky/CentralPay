"use client";

import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { ApiError } from "@/lib/api";
import { currentMonth } from "@/lib/format";
import { ToastProvider } from "./ui";

function redirectToLoginOn401(error: unknown) {
  if (error instanceof ApiError && error.status === 401 && typeof window !== "undefined" && window.location.pathname.startsWith("/app")) {
    const next = encodeURIComponent(window.location.pathname + window.location.search);
    // Fora da árvore React (cache global): recarga completa também limpa estado em memória.
    // eslint-disable-next-line @next/next/no-location-assign-relative-destination
    window.location.assign(`/login?next=${next}`);
  }
}

export function Providers({ children }: { children: ReactNode }) {
  const [client] = useState(
    () =>
      new QueryClient({
        queryCache: new QueryCache({ onError: redirectToLoginOn401 }),
        mutationCache: new MutationCache({ onError: redirectToLoginOn401 }),
        defaultOptions: {
          queries: {
            staleTime: 15_000,
            refetchOnWindowFocus: true,
            retry: (count, error) => !(error instanceof ApiError && error.status >= 400 && error.status < 500) && count < 2,
          },
        },
      }),
  );
  return (
    <QueryClientProvider client={client}>
      <ToastProvider>{children}</ToastProvider>
    </QueryClientProvider>
  );
}

// ---------- Filtros globais (competência e residência no cabeçalho) ----------

interface Filters {
  month: string;
  residenceId: string;
  setMonth: (month: string) => void;
  setResidenceId: (id: string) => void;
}

const FilterContext = createContext<Filters | null>(null);
const STORAGE_KEY = "centralpay.filters";

/** Preferência de UI por aba (sessionStorage); a fonte de verdade dos dados é sempre a API. */
export function FilterProvider({ children }: { children: ReactNode }) {
  const [month, setMonthState] = useState(() => currentMonth());
  const [residenceId, setResidenceState] = useState("");

  useEffect(() => {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      if (raw) {
        const saved = JSON.parse(raw) as { month?: string; residenceId?: string };
        // eslint-disable-next-line react-hooks/set-state-in-effect -- restaura preferência salva após a hidratação
        if (saved.month && /^\d{4}-\d{2}$/.test(saved.month)) setMonthState(saved.month);
        if (typeof saved.residenceId === "string") setResidenceState(saved.residenceId);
      }
    } catch {
      // armazenamento indisponível: usa padrões
    }
  }, []);

  const persist = useCallback((next: { month: string; residenceId: string }) => {
    try {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify(next));
    } catch {
      // ignora
    }
  }, []);

  const value = useMemo<Filters>(
    () => ({
      month,
      residenceId,
      setMonth: (m) => {
        setMonthState(m);
        persist({ month: m, residenceId });
      },
      setResidenceId: (id) => {
        setResidenceState(id);
        persist({ month, residenceId: id });
      },
    }),
    [month, residenceId, persist],
  );

  return <FilterContext.Provider value={value}>{children}</FilterContext.Provider>;
}

export function useFilters(): Filters {
  const ctx = useContext(FilterContext);
  if (!ctx) throw new Error("useFilters fora de FilterProvider");
  return ctx;
}
