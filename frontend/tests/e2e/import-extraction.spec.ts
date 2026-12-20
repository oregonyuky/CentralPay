import path from "node:path";
import { fileURLToPath } from "node:url";
import { expect, test } from "@playwright/test";

/**
 * Fase 2, etapa 2: upload manual → leitura automática pelo worker → sugestões na revisão → confirmação pelo titular.
 * Fatura fictícia (empresa, CNPJ de exemplo e código sintético). Requer API + worker + frontend rodando.
 */
const fixture = path.join(path.dirname(fileURLToPath(import.meta.url)), "fixtures", "conta-agua-ficticia.pdf");

test("PDF enviado é lido e os campos são sugeridos, sem confirmação automática", async ({ page }, testInfo) => {
  test.setTimeout(90_000);
  const email = `e2e-import-${testInfo.project.name}-${Date.now()}@teste.local`;

  await page.goto("/cadastro");
  await page.getByLabel("Nome").fill("Pessoa E2E Importação");
  await page.getByLabel("E-mail").fill(email);
  await page.getByLabel("Senha").fill("senha-e2e-segura-123");
  await page.getByRole("checkbox").check();
  await page.getByRole("button", { name: "Criar conta" }).click();
  await expect(page).toHaveURL(/\/app\/residencias/);

  await page.getByRole("button", { name: "Nova residência" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Casa E2E");
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Casa E2E" })).toBeVisible();

  await page.goto("/app/fornecedores");
  await page.getByRole("button", { name: "Novo fornecedor" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Água Fictícia E2E");
  await page.getByRole("dialog").getByLabel("Categoria padrão").selectOption({ label: "Água" });
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Água Fictícia E2E" })).toBeVisible();

  // Upload: abre a revisão; o worker lê o PDF em segundo plano.
  await page.goto("/app/importacoes");
  await page.locator('input[type="file"]').setInputFiles(fixture);
  await expect(page).toHaveURL(/\/app\/importacoes\/[0-9a-f-]{36}$/);
  await expect(page.getByText("Sugestões lidas do documento")).toBeVisible({ timeout: 45_000 });

  // Sugestões preenchidas no formulário; o código só aparece mascarado.
  await expect(page.getByLabel("Valor (R$)")).toHaveValue("110,40");
  await expect(page.getByLabel("Vencimento")).toHaveValue("2027-01-15");
  await expect(page.getByText(/^Atual: 82800••••••\d{4}\./)).toBeVisible();

  // Nada entrou nos totais antes da confirmação.
  const review = page.url();
  await page.goto("/app/dashboard");
  await expect(page.getByRole("link", { name: /Total do mês/ })).toContainText("R$ 0,00");
  await page.goto("/app/importacoes");
  await expect(page.getByRole("listitem").getByText("Aguardando revisão")).toBeVisible();
  await page.getByRole("link", { name: "Revisar" }).click();
  await expect(page).toHaveURL(review);
  await expect(page.getByText("Sugestões lidas do documento")).toBeVisible();

  await page.getByLabel("Fornecedor").selectOption({ label: "Água Fictícia E2E" });
  await page.getByLabel("Categoria").selectOption({ label: "Água" });
  await page.getByRole("button", { name: "Confirmar conta" }).click();
  await expect(page).toHaveURL(/\/app\/contas\/[0-9a-f-]{36}$/);
  await expect(page.getByText("R$ 110,40").first()).toBeVisible();
  await expect(page.getByText(/82800••••••\d{4}/).first()).toBeVisible();
});
