import { expect, test } from "@playwright/test";

/**
 * Fase 3 (RF-051): conectar um provedor de faturas → boletos em aberto chegam para revisão → confirmar → desconectar.
 * Roda contra o DDA SIMULADO (Providers:EnableSimulated, só em Development): boletos fictícios do banco 999,
 * nada sai para bancos. O simulado traz, por mês, um condomínio (com PDF) e uma escola (só dados),
 * mais um pago e um cancelado, que não podem entrar. Requer API + worker + frontend rodando.
 */
test("boletos em aberto do DDA chegam para revisão e a desconexão revoga o acesso", async ({ page }, testInfo) => {
  test.setTimeout(120_000);
  const email = `e2e-dda-${testInfo.project.name}-${Date.now()}@teste.local`;

  await page.goto("/cadastro");
  await page.getByLabel("Nome").fill("Pessoa E2E DDA");
  await page.getByLabel("E-mail").fill(email);
  await page.getByLabel("Senha").fill("senha-e2e-segura-123");
  await page.getByRole("checkbox").check();
  await page.getByRole("button", { name: "Criar conta" }).click();
  await expect(page).toHaveURL(/\/app\/residencias/);

  await page.getByRole("button", { name: "Nova residência" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Casa E2E");
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Casa E2E" })).toBeVisible();

  // O fornecedor com o mesmo nome do beneficiário é reconhecido sozinho (sem diferenciar acentos).
  await page.goto("/app/fornecedores");
  await page.getByRole("button", { name: "Novo fornecedor" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Condominio Residencial Ficticio");
  await page.getByRole("dialog").getByLabel("Categoria padrão").selectOption({ label: "Condomínio" });
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Condominio Residencial Ficticio" })).toBeVisible();

  await page.goto("/app/integracoes");
  const card = page.getByRole("article").filter({ has: page.getByRole("heading", { name: "DDA simulado" }) });
  await expect(card.getByText("Não conectado")).toBeVisible();
  await expect(card.getByText("Provedor simulado")).toBeVisible();
  await expect(card.getByText(/Não inclui contas de consumo/)).toBeVisible();

  // Sem consentimento não conecta.
  const connect = card.getByRole("button", { name: "Conectar DDA simulado" });
  await expect(connect).toBeDisabled();
  await card.getByRole("checkbox", { name: /Autorizo/ }).check();
  await connect.click();
  await expect(card.getByText("Conectado", { exact: true })).toBeVisible();
  await expect(card.getByRole("link", { name: "4 aguardando revisão" })).toBeVisible({ timeout: 45_000 });
  await expect(card.getByText(/faturas encontradas \(4 em aberto\)/)).toBeVisible();

  // Na fila: 2 meses × (condomínio + escola). Pagos e cancelados ficaram de fora.
  await page.goto("/app/importacoes");
  const items = page.getByRole("listitem");
  await expect(items).toHaveCount(4);
  await expect(items.filter({ hasText: "DDA · Escola Fictícia de Idiomas" })).toHaveCount(2);

  // Escola: só dados, sem PDF.
  await items.filter({ hasText: "Escola Fictícia de Idiomas" }).first().getByRole("link", { name: "Revisar" }).click();
  await expect(page.getByRole("heading", { name: "Revisar fatura" })).toBeVisible();
  await expect(page.getByText("Consultado via DDA")).toBeVisible();
  await expect(page.getByText(/O provedor não enviou o PDF/)).toBeVisible();
  await expect(page.getByText("Dados informados pelo provedor")).toBeVisible();
  await expect(page.getByRole("button", { name: "Ler o documento de novo" })).toHaveCount(0);
  await expect(page.getByLabel("Valor (R$)")).toHaveValue("389,90");
  await expect(page.getByText(/^Atual: 9999\d••••••\d{4}\./)).toBeVisible();

  // Condomínio: com PDF e com fornecedor já reconhecido; confirmar vira conta em aberto.
  await page.goto("/app/importacoes");
  await items.filter({ hasText: "Condomínio Residencial Fictício" }).first().getByRole("link", { name: "Revisar" }).click();
  await expect(page.getByLabel("Valor (R$)")).toHaveValue("650,00");
  await expect(page.getByLabel("Fornecedor")).toHaveValue(/[0-9a-f-]{36}/);
  await expect(page.getByLabel("Categoria")).toHaveValue(/[0-9a-f-]{36}/);
  await page.getByRole("button", { name: "Confirmar conta" }).click();
  await expect(page).toHaveURL(/\/app\/contas\/[0-9a-f-]{36}$/);
  await expect(page.getByText("R$ 650,00").first()).toBeVisible();

  // Desconectar: revoga e descarta as que ainda aguardam revisão; a conta confirmada fica.
  await page.goto("/app/integracoes");
  await card.getByRole("button", { name: "Desconectar" }).click();
  const dialog = page.getByRole("dialog", { name: "Desconectar DDA simulado?" });
  await dialog.getByRole("checkbox", { name: /Descartar também/ }).check();
  await dialog.getByRole("button", { name: "Desconectar e revogar" }).click();
  await expect(card.getByText("Desconectado")).toBeVisible();
  await expect(card.getByRole("button", { name: "Conectar DDA simulado" })).toBeVisible();

  await page.goto("/app/importacoes");
  await expect(page.getByRole("listitem").filter({ hasText: "Descartada por você" })).toHaveCount(3);
  await expect(page.getByRole("listitem").filter({ hasText: "Concluído" })).toHaveCount(1);
});
