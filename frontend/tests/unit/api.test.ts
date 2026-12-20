import { ApiError, api, resetCsrf } from "@/lib/api";

function json(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

describe("cliente da API", () => {
  beforeEach(() => resetCsrf());
  afterEach(() => vi.restoreAllMocks());

  it("envia token CSRF em requisições não seguras e renova após CSRF_INVALIDO", async () => {
    const calls: { url: string; headers: Record<string, string> }[] = [];
    let csrfCount = 0;
    let postCount = 0;
    vi.spyOn(globalThis, "fetch").mockImplementation(async (input, init) => {
      const url = String(input);
      calls.push({ url, headers: (init?.headers ?? {}) as Record<string, string> });
      if (url.endsWith("/auth/csrf")) return json(200, { token: `t${++csrfCount}` });
      postCount++;
      return postCount === 1 ? json(400, { code: "CSRF_INVALIDO", message: "expirado" }) : json(200, { ok: true });
    });

    const result = await api<{ ok: boolean }>("/residences", { method: "POST", body: { name: "Casa" } });
    expect(result.ok).toBe(true);
    const posts = calls.filter((c) => c.url.endsWith("/residences"));
    expect(posts.map((p) => p.headers["X-CSRF-TOKEN"])).toEqual(["t1", "t2"]);
  });

  it("converte Problem Details em ApiError com campos", async () => {
    vi.spyOn(globalThis, "fetch").mockResolvedValue(
      json(400, { code: "VALIDACAO", message: "Há campos inválidos.", fieldErrors: { amount: ["Informe um valor maior que zero."] } }),
    );
    const error = await api("/invoices").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).fieldError("amount")).toBe("Informe um valor maior que zero.");
    expect((error as ApiError).status).toBe(400);
  });

  it("envia Idempotency-Key quando informado", async () => {
    const spy = vi.spyOn(globalThis, "fetch").mockImplementation(async (input) =>
      String(input).endsWith("/auth/csrf") ? json(200, { token: "t" }) : json(201, { id: "1" }),
    );
    await api("/invoices/1/payments/manual", { method: "POST", body: {}, idempotencyKey: "k-1" });
    const last = spy.mock.calls.at(-1)!;
    expect((last[1]?.headers as Record<string, string>)["Idempotency-Key"]).toBe("k-1");
  });
});
