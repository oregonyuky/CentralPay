// Cliente HTTP da API. Mesma origem (rewrite do Next), cookies HttpOnly e token CSRF em cabeçalho.

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly details: unknown;
  readonly traceId?: string;

  constructor(status: number, code: string, message: string, fieldErrors?: Record<string, string[]>, details?: unknown, traceId?: string) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.fieldErrors = fieldErrors ?? {};
    this.details = details;
    this.traceId = traceId;
  }

  fieldError(field: string): string | undefined {
    return this.fieldErrors[field]?.[0];
  }
}

const BASE = "/api/v1";
let csrfToken: string | null = null;
let csrfPromise: Promise<string> | null = null;

async function fetchCsrf(): Promise<string> {
  const response = await fetch(`${BASE}/auth/csrf`, { credentials: "same-origin", cache: "no-store" });
  if (!response.ok) {
    throw new ApiError(response.status, "CSRF_INDISPONIVEL", "Não foi possível iniciar uma sessão segura. Recarregue a página.");
  }
  const data = (await response.json()) as { token: string };
  csrfToken = data.token;
  return data.token;
}

async function getCsrf(force = false): Promise<string> {
  if (!force && csrfToken) return csrfToken;
  csrfPromise ??= fetchCsrf().finally(() => {
    csrfPromise = null;
  });
  return csrfPromise;
}

/** Deve ser chamado após login, cadastro e logout (o token é vinculado à identidade). */
export function resetCsrf(): void {
  csrfToken = null;
}

export interface RequestOptions {
  method?: "GET" | "POST" | "PATCH" | "PUT" | "DELETE";
  body?: unknown;
  idempotencyKey?: string;
  signal?: AbortSignal;
}

function isUnsafe(method: string): boolean {
  return !["GET", "HEAD", "OPTIONS"].includes(method);
}

async function toError(response: Response): Promise<ApiError> {
  let payload: Record<string, unknown> = {};
  try {
    payload = (await response.json()) as Record<string, unknown>;
  } catch {
    // corpo vazio ou não-JSON
  }
  const code = typeof payload.code === "string" ? payload.code : `HTTP_${response.status}`;
  const message =
    typeof payload.message === "string"
      ? payload.message
      : response.status === 401
        ? "Sua sessão expirou. Entre novamente."
        : response.status >= 500
          ? "O servidor encontrou um erro. Tente novamente em instantes."
          : "Não foi possível concluir a operação.";
  return new ApiError(
    response.status,
    code,
    message,
    payload.fieldErrors as Record<string, string[]> | undefined,
    payload.details,
    typeof payload.traceId === "string" ? payload.traceId : undefined,
  );
}

export async function apiFetch(path: string, options: RequestOptions = {}, retried = false): Promise<Response> {
  const method = options.method ?? "GET";
  const headers: Record<string, string> = { Accept: "application/json" };
  let body: BodyInit | undefined;

  if (options.body instanceof FormData) {
    body = options.body;
  } else if (options.body !== undefined) {
    headers["Content-Type"] = "application/json";
    body = JSON.stringify(options.body);
  }

  if (isUnsafe(method)) {
    headers["X-CSRF-TOKEN"] = await getCsrf();
  }
  if (options.idempotencyKey) {
    headers["Idempotency-Key"] = options.idempotencyKey;
  }

  let response: Response;
  try {
    response = await fetch(`${BASE}${path}`, { method, headers, body, credentials: "same-origin", cache: "no-store", signal: options.signal });
  } catch (e) {
    if (e instanceof DOMException && e.name === "AbortError") throw e;
    throw new ApiError(0, "REDE_INDISPONIVEL", "Sem conexão com o servidor. Verifique sua internet e tente novamente.");
  }

  if (!response.ok) {
    const error = await toError(response);
    if (error.code === "CSRF_INVALIDO" && !retried) {
      await getCsrf(true);
      return apiFetch(path, options, true);
    }
    throw error;
  }
  return response;
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const response = await apiFetch(path, options);
  if (response.status === 204) return undefined as T;
  const text = await response.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** Monta query string ignorando valores vazios. */
export function qs(params: Record<string, string | number | boolean | null | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== "") search.set(key, String(value));
  }
  const s = search.toString();
  return s ? `?${s}` : "";
}

export function newIdempotencyKey(): string {
  return typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

/** Baixa um arquivo de rota autenticada (download via Blob, sem expor URL pública). */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const response = await apiFetch(path);
  const disposition = response.headers.get("Content-Disposition") ?? "";
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
  const name = match?.[1] ? decodeURIComponent(match[1]) : fallbackName;
  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
