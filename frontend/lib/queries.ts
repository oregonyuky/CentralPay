"use client";

import { useQuery } from "@tanstack/react-query";
import { api, qs } from "./api";
import type {
  CalendarData,
  Category,
  Dashboard,
  ImportDetail,
  ImportItem,
  InvoiceDetail,
  InvoiceProvider,
  InvoiceEvent,
  InvoiceListItem,
  Me,
  NotificationList,
  NotificationPreferences,
  Paged,
  PaymentOptions,
  PrivacyRequestItem,
  Recurrence,
  Integration,
  Residence,
  Supplier,
} from "./types";

export const keys = {
  me: ["me"] as const,
  residences: (all = false) => ["residences", all] as const,
  categories: (all = false) => ["categories", all] as const,
  suppliers: (all = false) => ["suppliers", all] as const,
  supplier: (id: string) => ["supplier", id] as const,
  invoices: (params: Record<string, unknown>) => ["invoices", params] as const,
  invoice: (id: string) => ["invoice", id] as const,
  events: (id: string) => ["invoice-events", id] as const,
  paymentOptions: (id: string) => ["payment-options", id] as const,
  dashboard: (params: Record<string, unknown>) => ["dashboard", params] as const,
  calendar: (params: Record<string, unknown>) => ["calendar", params] as const,
  recurrences: ["recurrences"] as const,
  imports: (params: Record<string, unknown>) => ["imports", params] as const,
  importDetail: (id: string) => ["import", id] as const,
  notifications: (params: Record<string, unknown>) => ["notifications", params] as const,
  notificationPrefs: ["notification-preferences"] as const,
  privacy: ["privacy-requests"] as const,
  integrations: ["integrations"] as const,
  providers: ["integrations", "providers"] as const,
};

/** Chaves invalidadas após qualquer alteração em faturas (totais e listas dependem delas). */
export const invoiceRelatedKeys = [["invoices"], ["invoice"], ["invoice-events"], ["payment-options"], ["dashboard"], ["calendar"], ["imports"], ["import"], ["recurrences"]];

export function useIntegrations(options: { pollWhile?: (data: Integration[] | undefined) => boolean } = {}) {
  return useQuery({
    queryKey: keys.integrations,
    queryFn: () => api<Integration[]>("/integrations"),
    // Depois de "Sincronizar agora", acompanha o worker até a sincronização terminar.
    refetchInterval: (q) => (options.pollWhile?.(q.state.data) ? 3000 : false),
  });
}

export function useProviders(options: { pollWhile?: (data: InvoiceProvider[] | undefined) => boolean } = {}) {
  return useQuery({
    queryKey: keys.providers,
    queryFn: () => api<InvoiceProvider[]>("/integrations/providers"),
    refetchInterval: (q) => (options.pollWhile?.(q.state.data) ? 3000 : false),
  });
}

export function useMe() {
  return useQuery({ queryKey: keys.me, queryFn: () => api<Me>("/auth/me"), retry: false, staleTime: 60_000 });
}

export function useResidences(includeArchived = false) {
  return useQuery({ queryKey: keys.residences(includeArchived), queryFn: () => api<Residence[]>(`/residences${qs({ includeArchived })}`) });
}

export function useCategories(includeArchived = false) {
  return useQuery({ queryKey: keys.categories(includeArchived), queryFn: () => api<Category[]>(`/categories${qs({ includeArchived })}`) });
}

export function useSuppliers(includeArchived = false) {
  return useQuery({ queryKey: keys.suppliers(includeArchived), queryFn: () => api<Supplier[]>(`/suppliers${qs({ includeArchived })}`) });
}

export function useInvoices(params: Record<string, string | number | undefined>) {
  return useQuery({
    queryKey: keys.invoices(params),
    queryFn: () => api<Paged<InvoiceListItem>>(`/invoices${qs(params)}`),
    placeholderData: (prev) => prev,
  });
}

export function useInvoice(id: string) {
  return useQuery({ queryKey: keys.invoice(id), queryFn: () => api<InvoiceDetail>(`/invoices/${id}`) });
}

export function useInvoiceEvents(id: string) {
  return useQuery({ queryKey: keys.events(id), queryFn: () => api<InvoiceEvent[]>(`/invoices/${id}/events`) });
}

export function usePaymentOptions(id: string, enabled = true) {
  return useQuery({ queryKey: keys.paymentOptions(id), queryFn: () => api<PaymentOptions>(`/invoices/${id}/payment-options`), enabled });
}

export function useDashboard(params: Record<string, string | undefined>) {
  return useQuery({ queryKey: keys.dashboard(params), queryFn: () => api<Dashboard>(`/dashboard${qs(params)}`), placeholderData: (prev) => prev });
}

export function useCalendar(params: Record<string, string | undefined>) {
  return useQuery({ queryKey: keys.calendar(params), queryFn: () => api<CalendarData>(`/calendar${qs(params)}`), placeholderData: (prev) => prev });
}

export function useRecurrences() {
  return useQuery({ queryKey: keys.recurrences, queryFn: () => api<Recurrence[]>("/recurrences") });
}

export function useImports(params: Record<string, string | number | undefined>) {
  return useQuery({ queryKey: keys.imports(params), queryFn: () => api<Paged<ImportItem>>(`/imports${qs(params)}`) });
}

export function useImportDetail(id: string) {
  return useQuery({
    queryKey: keys.importDetail(id),
    queryFn: () => api<ImportDetail>(`/imports/${id}`),
    // Enquanto a leitura automática não termina, consulta de novo a cada 2 s.
    refetchInterval: (q) => (q.state.data?.import.extraction?.status === "PENDENTE" ? 2000 : false),
  });
}

export function useNotifications(params: Record<string, string | number | boolean | undefined>) {
  return useQuery({
    queryKey: keys.notifications(params),
    queryFn: () => api<NotificationList>(`/notifications${qs(params)}`),
    refetchInterval: 60_000,
  });
}

export function useNotificationPreferences() {
  return useQuery({ queryKey: keys.notificationPrefs, queryFn: () => api<NotificationPreferences>("/notification-preferences") });
}

export function usePrivacyRequests() {
  return useQuery({
    queryKey: keys.privacy,
    queryFn: () => api<PrivacyRequestItem[]>("/privacy/requests"),
    refetchInterval: (q) => (q.state.data?.some((r) => r.status === "SOLICITADA" || r.status === "PROCESSANDO") ? 3000 : false),
  });
}
