import { render, screen, within } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { ToastProvider } from "@/components/ui";
import { GmailCard } from "@/features/integrations/gmail-card";
import type { Integration } from "@/lib/types";

const base: Integration = {
  id: null,
  type: "GMAIL",
  status: "NAO_CONECTADA",
  available: true,
  testMode: false,
  accountReference: null,
  consentAt: null,
  lastSyncAt: null,
  lastSyncFound: null,
  lastSyncSubjectRejected: null,
  lastSyncMessages: null,
  lastSyncImported: null,
  searchSince: null,
  lastErrorCode: null,
  syncEnabled: false,
  initialDays: 90,
  syncIntervalHours: 6,
  importedCount: 0,
  pendingReviewCount: 0,
  rules: [],
};

function renderWith(integration: Integration, props: { returnStatus?: string; returnReason?: string } = {}) {
  vi.spyOn(globalThis, "fetch").mockImplementation(async (input) => {
    const url = String(input);
    const body = url.includes("/integrations") ? [integration] : url.includes("/suppliers") ? [{ id: "s1", name: "Água Fictícia" }] : { token: "t" };
    return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } });
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={client}>
      <ToastProvider>{children}</ToastProvider>
    </QueryClientProvider>
  );
  return render(<GmailCard {...props} />, { wrapper });
}

describe("GmailCard", () => {
  afterEach(() => vi.restoreAllMocks());

  it("explica o que é acessado antes de conectar (RF-037)", async () => {
    renderWith(base);
    expect(await screen.findByRole("button", { name: "Conectar Gmail" })).toBeInTheDocument();
    expect(screen.getByText(/Somente leitura/)).toBeInTheDocument();
    expect(screen.getByText(/O texto do e-mail não é guardado/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Sincronizar agora" })).not.toBeInTheDocument();
  });

  it("mostra o motivo quando o retorno do Google falha", async () => {
    renderWith(base, { returnStatus: "erro", returnReason: "AUTORIZACAO_NEGADA" });
    expect(await screen.findByText(/Você não autorizou o acesso/)).toBeInTheDocument();
  });

  it("não oferece conexão sem credenciais no servidor", async () => {
    renderWith({ ...base, available: false });
    expect(await screen.findByText(/ainda não foi configurada neste servidor/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Conectar Gmail" })).not.toBeInTheDocument();
  });

  it("conectado: conta mascarada, regras e sincronização periódica desligada por padrão", async () => {
    renderWith({
      ...base,
      id: "g1",
      status: "ATIVA",
      accountReference: "ti•••@gmail.com",
      consentAt: "2026-12-20T12:00:00Z",
      rules: [{ id: "r1", senderPattern: "@agua-ficticia.example", subjectTerms: "fatura", supplierId: "s1", supplierName: "Água Fictícia", active: true }],
    });
    expect(await screen.findByText("ti•••@gmail.com")).toBeInTheDocument();
    const rules = screen.getByRole("region", { name: "Remetentes autorizados" });
    expect(within(rules).getByText("Qualquer endereço @agua-ficticia.example")).toBeInTheDocument();
    expect(within(rules).getByText(/Água Fictícia · assunto com "fatura"/)).toBeInTheDocument();
    expect(screen.getByRole("checkbox", { name: /Sincronizar automaticamente a cada 6 horas/ })).not.toBeChecked();
    expect(screen.getByRole("button", { name: "Sincronizar agora" })).toBeEnabled();
  });

  it("explica o que conferir quando a sincronização não encontra e-mails", async () => {
    renderWith({ ...base, id: "g1", status: "ATIVA", lastSyncAt: "2026-12-24T12:00:00Z", lastSyncMessages: 0, lastSyncImported: 0, searchSince: "2026-09-25T12:00:00Z" });
    expect(await screen.findByText("Nenhum e-mail encontrado na última sincronização")).toBeInTheDocument();
    expect(screen.getByText(/a partir de 25\/09\/2026/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Buscar de novo nos últimos 90 dias" })).toBeInTheDocument();
    expect(screen.getByText(/clique no nome de quem enviou/)).toBeInTheDocument();
  });

  it("diz quando o assunto da regra recusou os e-mails encontrados", async () => {
    renderWith({ ...base, id: "g1", status: "ATIVA", lastSyncAt: "2026-12-24T12:00:00Z", lastSyncFound: 12, lastSyncSubjectRejected: 12, lastSyncMessages: 0, lastSyncImported: 0 });
    expect(await screen.findByText("O Gmail encontrou 12 e-mails, mas a regra recusou")).toBeInTheDocument();
    expect(screen.getByText("termos do assunto")).toBeInTheDocument();
  });

  it("mostra quantas faturas novas chegaram", async () => {
    renderWith({ ...base, id: "g1", status: "ATIVA", lastSyncAt: "2026-12-24T12:00:00Z", lastSyncMessages: 2, lastSyncImported: 1 });
    expect(await screen.findByText(/2 e-mails encontrados/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Revisar em Importações" })).toBeInTheDocument();
  });

  it("pede reconexão quando o acesso foi revogado, mantendo as regras", async () => {
    renderWith({
      ...base,
      id: "g1",
      status: "REQUER_RECONEXAO",
      lastErrorCode: "AUTORIZACAO_REVOGADA",
      rules: [{ id: "r1", senderPattern: "faturas@agua-ficticia.example", subjectTerms: null, supplierId: "s1", supplierName: "Água Fictícia", active: true }],
    });
    expect(await screen.findByText(/revogado ou expirou/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Reconectar Gmail" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Sincronizar agora" })).toBeDisabled();
  });
});
