import { expect, test } from "@playwright/test";

/**
 * Fluxo E2E do MVP (14.2): cadastro/login → residência → fornecedor → conta → confirmação → dashboard
 * → pagamento informado → correção → exportação. Dados fictícios; nenhuma movimentação financeira.
 */
function isoInDays(days: number): string {
  const now = new Date(Date.now() + days * 86_400_000);
  return new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo", year: "numeric", month: "2-digit", day: "2-digit" }).format(now);
}

test("fluxo ponta a ponta do MVP", async ({ page }, testInfo) => {
  const email = `e2e-${testInfo.project.name}-${Date.now()}@teste.local`;
  const password = "senha-e2e-segura-123";

  // Cadastro
  await page.goto("/cadastro");
  await page.getByLabel("Nome").fill("Pessoa E2E");
  await page.getByLabel("E-mail").fill(email);
  await page.getByLabel("Senha").fill(password);
  await page.getByRole("checkbox").check();
  await page.getByRole("button", { name: "Criar conta" }).click();
  await expect(page).toHaveURL(/\/app\/residencias/);

  // Residência
  await page.getByRole("button", { name: "Nova residência" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Casa E2E");
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Casa E2E" })).toBeVisible();

  // Fornecedor
  await page.goto("/app/fornecedores");
  await page.getByRole("button", { name: "Novo fornecedor" }).click();
  const supplierDialog = page.getByRole("dialog");
  await supplierDialog.getByLabel("Nome").fill("Energia Fictícia E2E");
  await supplierDialog.getByLabel("Categoria padrão").selectOption({ label: "Energia" });
  await supplierDialog.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Energia Fictícia E2E" })).toBeVisible();

  // Nova conta e confirmação
  await page.goto("/app/contas/nova");
  await page.getByLabel("Fornecedor").selectOption({ label: "Energia Fictícia E2E" });
  await page.getByLabel("Valor (R$)").fill("300,00");
  await page.getByLabel("Vencimento").fill(isoInDays(5));
  await page.getByRole("button", { name: "Salvar e confirmar" }).click();
  await expect(page).toHaveURL(/\/app\/contas\/[0-9a-f-]{36}$/);
  await expect(page.getByText("R$ 300,00").first()).toBeVisible();
  await expect(page.getByText("Aberta", { exact: true })).toBeVisible();

  // Dashboard reflete o total
  await page.goto("/app/dashboard");
  await expect(page.getByRole("link", { name: /Total do mês/ })).toContainText("300,00");
  await page.getByRole("link", { name: /Energia Fictícia E2E/ }).first().click();

  // Pagamento informado
  await page.getByRole("button", { name: "Registrar pagamento" }).click();
  const payDialog = page.getByRole("dialog");
  await payDialog.getByLabel("Método").selectOption({ label: "Pix" });
  await payDialog.getByRole("button", { name: "Registrar" }).click();
  await expect(page.getByText("Pagamento informado").first()).toBeVisible();
  await expect(page.getByText(/Confirmado pelo banco/)).toHaveCount(0);

  // Correção do registro
  await page.getByRole("button", { name: "Corrigir registro de pagamento" }).click();
  await page.getByRole("dialog").getByLabel("Motivo da correção").fill("Pagamento não concluído no banco");
  await page.getByRole("dialog").getByRole("button", { name: "Corrigir registro" }).click();
  await expect(page.getByRole("button", { name: "Registrar pagamento" })).toBeVisible();

  // Exportação CSV
  await page.goto("/app/contas");
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Exportar CSV" }).click();
  const file = await download;
  expect(file.suggestedFilename()).toMatch(/\.csv$/);

  // Sair
  await page.goto("/app/configuracoes");
  await expect(page.getByRole("heading", { name: "Configurações" })).toBeVisible();
});

test("rotas privadas exigem sessão", async ({ page }) => {
  await page.goto("/app/dashboard");
  await expect(page).toHaveURL(/\/login/);
});
