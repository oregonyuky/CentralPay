import { fireEvent, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { ToastProvider } from "@/components/ui";
import { ProvidersSection } from "@/features/integrations/provider-card";
import type { InvoiceProvider, ProviderConnection } from "@/lib/types";

const provider: InvoiceProvider = {
  key: "simulado-dda",
  name: "DDA simulado",
  kind: "DDA",
  capabilities: ["BOLETOS_REGISTRADOS", "CODIGO_DE_PAGAMENTO"],
  coverage: "Boletos registrados no seu CPF. Não inclui contas de consumo.",
  consentText: "Autorizo a consulta dos boletos registrados no meu CPF.",
  isSimulated: true,
  revokesRemotely: true,
  syncIntervalHours: 24,
  connection: null,
};

const active: ProviderConnection = {
  id: "c1",
  status: "ATIVA",
  accountReference: "CPF •••.•••.•••-00 (simulado)",
  consentAt: "2026-12-20T12:00:00Z",
  lastSyncAt: "2026-12-20T12:01:00Z",
  lastSyncFound: 7,
  lastSyncOpen: 4,
  lastSyncImported: 4,
  searchSince: "2026-10-21",
  lastErrorCode: null,
  syncEnabled: true,
  initialDays: 60,
  importedCount: 4,
  pendingReviewCount: 4,
};

function renderWith(list: InvoiceProvider[]) {
  const fetchMock = vi.spyOn(globalThis, "fetch").mockImplementation(async (input) => {
    const url = String(input);
    const body = url.includes("/integrations/providers") ? list : { token: "t" };
    return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } });
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={client}>
      <ToastProvider>{children}</ToastProvider>
    </QueryClientProvider>
  );
  render(<ProvidersSection />, { wrapper });
  return fetchMock;
}

describe("ProvidersSection", () => {
  afterEach(() => vi.restoreAllMocks());
  beforeAll(() => {
    // O jsdom não implementa <dialog>: o modal só precisa abrir.
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) {
      this.open = false;
    };
  });

  it("continua indisponível quando não há parceiro contratado", async () => {
    renderWith([]);
    expect(await screen.findByText("Indisponível · Fase 3")).toBeInTheDocument();
    expect(screen.getByText(/Nenhum banco ou fornecedor está contratado/)).toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("só conecta depois do consentimento e avisa que o provedor é simulado", async () => {
    const fetchMock = renderWith([provider]);
    const connect = await screen.findByRole("button", { name: "Conectar DDA simulado" });
    expect(screen.getByText("Provedor simulado")).toBeInTheDocument();
    expect(screen.getByText(/Não inclui contas de consumo/)).toBeInTheDocument();
    expect(screen.getByText("Boletos registrados no seu CPF")).toBeInTheDocument();
    expect(connect).toBeDisabled();

    fireEvent.click(screen.getByRole("checkbox", { name: /Autorizo a consulta/ }));
    expect(connect).toBeEnabled();
    fireEvent.click(connect);
    await vi.waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("/integrations/providers/simulado-dda/connect"), expect.objectContaining({ method: "POST", body: JSON.stringify({ consent: true }) })),
    );
  });

  it("mostra o resultado da última consulta e as ações quando conectado", async () => {
    renderWith([{ ...provider, connection: active }]);
    expect(await screen.findByText(/7 faturas encontradas/)).toBeInTheDocument();
    expect(screen.getByText(/4 em aberto/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "4 aguardando revisão" })).toHaveAttribute("href", "/app/importacoes?status=REVISAO");
    expect(screen.getByRole("button", { name: "Consultar agora" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Buscar de novo nos últimos 60 dias" })).toBeInTheDocument();
    expect(screen.getByRole("checkbox", { name: /Consultar automaticamente a cada 24 horas/ })).toBeChecked();
    expect(screen.queryByRole("button", { name: /Conectar/ })).not.toBeInTheDocument();
  });

  it("pede reconexão quando o acesso foi revogado", async () => {
    renderWith([{ ...provider, connection: { ...active, status: "REQUER_RECONEXAO", lastErrorCode: "AUTORIZACAO_REVOGADA" } }]);
    expect(await screen.findByText("Reconecte para continuar recebendo faturas")).toBeInTheDocument();
    expect(screen.getByText(/revogado ou expirou no provedor/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Reconectar DDA simulado" })).toBeDisabled();
  });

  it("Open Finance do Pluggy: não promete revogar no provedor ao desconectar", async () => {
    renderWith([
      {
        ...provider,
        key: "pluggy",
        name: "Open Finance (Pluggy)",
        kind: "OPEN_FINANCE",
        capabilities: ["FATURAS_DE_CARTAO", "PAGAMENTOS_REALIZADOS"],
        isSimulated: false,
        revokesRemotely: false,
        connection: active,
      },
    ]);
    expect(await screen.findByText(/Open Finance · faturas em aberto/)).toBeInTheDocument();
    expect(screen.getByText("Faturas dos cartões de crédito")).toBeInTheDocument();
    expect(screen.getByText(/Avisa quando uma conta em aberto aparece paga/)).toBeInTheDocument();
    expect(screen.queryByText("Provedor simulado")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Desconectar" }));
    expect(await screen.findByText(/revogue em Pluggy Passport/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Desconectar e revogar" })).not.toBeInTheDocument();
  });
});
