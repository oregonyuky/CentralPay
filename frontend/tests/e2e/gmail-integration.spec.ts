import { expect, test } from "@playwright/test";

/**
 * Fase 2, etapa Gmail (CT-22): conectar → cadastrar remetente → sincronizar → revisar → desconectar.
 * Roda contra a caixa de e-mail SIMULADA (Gmail:Mode=Fake, só em Development): nada sai para o Google.
 * A caixa simulada tem uma fatura fictícia de faturas@agua-ficticia.example (R$ 98,76) e uma
 * propaganda de outro remetente, que não pode ser importada. Requer API + worker + frontend rodando.
 */
test("faturas do remetente cadastrado chegam para revisão e a desconexão revoga o acesso", async ({ page }, testInfo) => {
  test.setTimeout(120_000);
  const email = `e2e-gmail-${testInfo.project.name}-${Date.now()}@teste.local`;

  await page.goto("/cadastro");
  await page.getByLabel("Nome").fill("Pessoa E2E Gmail");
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

  // Antes de conectar: explicação do acesso e aviso de ambiente de teste.
  await page.goto("/app/integracoes");
  const card = page.getByRole("article").filter({ has: page.getByRole("heading", { name: "Gmail", exact: true }) });
  await expect(card.getByText("Não conectado")).toBeVisible();
  await expect(card.getByText(/Somente leitura/)).toBeVisible();
  await expect(card.getByText("Ambiente de teste")).toBeVisible();

  // A caixa simulada devolve direto ao callback, como se o titular tivesse autorizado no Google.
  await card.getByRole("button", { name: "Conectar Gmail" }).click();
  await expect(page).toHaveURL(/\/app\/integracoes\?gmail=conectado$/);
  await expect(card.getByText("Gmail conectado.")).toBeVisible();
  await expect(card.getByText("ti•••@gmail.com")).toBeVisible();

  // Sem remetente, não sincroniza.
  await expect(card.getByRole("button", { name: "Sincronizar agora" })).toBeDisabled();

  const rules = card.getByRole("region", { name: "Remetentes autorizados" });
  await rules.getByLabel("E-mail ou domínio do remetente").fill("não é e-mail");
  await rules.getByLabel("Fornecedor").selectOption({ label: "Água Fictícia E2E" });
  await rules.getByRole("button", { name: "Adicionar" }).click();
  await expect(rules.getByText(/inválido/)).toBeVisible();
  await rules.getByLabel("E-mail ou domínio do remetente").fill("faturas@agua-ficticia.example");
  await rules.getByRole("button", { name: "Adicionar" }).click();
  await expect(rules.getByRole("listitem").getByText("faturas@agua-ficticia.example")).toBeVisible();

  await expect(card.getByRole("checkbox", { name: /Sincronizar automaticamente/ })).not.toBeChecked();
  await card.getByRole("button", { name: "Sincronizar agora" }).click();
  await expect(card.getByRole("link", { name: "1 aguardando revisão" })).toBeVisible({ timeout: 45_000 });

  // Na fila: uma única importação, do remetente cadastrado (a propaganda ficou de fora).
  await page.goto("/app/importacoes");
  const items = page.getByRole("listitem");
  await expect(items).toHaveCount(1);
  await expect(items.first()).toContainText("Gmail · faturas@agua-ficticia.example");
  await items.first().getByRole("link", { name: "Revisar" }).click();
  await expect(page.getByText("Recebido pelo Gmail")).toBeVisible();
  await expect(page.getByText("Sugestões lidas do documento")).toBeVisible({ timeout: 45_000 });
  await expect(page.getByLabel("Valor (R$)")).toHaveValue("98,76");
  await expect(page.getByLabel("Fornecedor")).toHaveValue(/[0-9a-f-]{36}/);

  // Nada foi confirmado sozinho.
  await page.goto("/app/dashboard");
  await expect(page.getByRole("link", { name: /Total do mês/ })).toContainText("R$ 0,00");

  // Desconectar: revoga, mantém as regras e pode descartar a revisão pendente.
  await page.goto("/app/integracoes");
  await card.getByRole("button", { name: "Desconectar" }).click();
  const dialog = page.getByRole("dialog", { name: "Desconectar o Gmail?" });
  await dialog.getByRole("checkbox", { name: /Descartar também/ }).check();
  await dialog.getByRole("button", { name: "Desconectar e revogar" }).click();
  await expect(card.getByText("Desconectado")).toBeVisible();
  await expect(card.getByRole("button", { name: "Conectar Gmail" })).toBeVisible();

  await page.goto("/app/importacoes");
  await expect(page.getByRole("listitem").first()).toContainText("Descartada por você");
});
