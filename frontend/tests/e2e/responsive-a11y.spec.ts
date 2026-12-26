import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

/**
 * CT-26 (RNF-09/RNF-10): sem rolagem horizontal de 360 a 1440 px e sem violações WCAG 2.x A/AA
 * graves ou críticas apontadas pelo axe nas telas principais. Não substitui a revisão manual
 * (leitor de tela, contraste em estados, zoom 200%), mas impede regressões detectáveis.
 */
const widths = [360, 768, 1024, 1440];
const publicRoutes = ["/", "/login", "/cadastro", "/recuperar-senha", "/politica-de-privacidade"];
const appRoutes = [
  "/app/dashboard",
  "/app/contas",
  "/app/contas/nova",
  "/app/calendario",
  "/app/recorrencias",
  "/app/importacoes",
  "/app/fornecedores",
  "/app/categorias",
  "/app/residencias",
  "/app/relatorios",
  "/app/notificacoes",
  "/app/integracoes",
  "/app/configuracoes",
];

// Uma vez só (no projeto desktop): as larguras são definidas aqui, não pelo dispositivo do projeto.
test.skip(({ isMobile }) => isMobile, "As larguras são cobertas no projeto desktop.");

async function check(page: Page, route: string) {
  const problems: string[] = [];
  for (const width of widths) {
    await page.setViewportSize({ width, height: width < 500 ? 780 : 900 });
    await page.goto(route, { waitUntil: "networkidle" });
    const overflow = await page.evaluate(() => {
      const vw = document.documentElement.clientWidth;
      const extra = document.documentElement.scrollWidth - vw;
      if (extra <= 0) return null;
      // Elementos que passam da borda e cujo pai não passa: os responsáveis pela rolagem.
      const culprits = [...document.querySelectorAll("body *")]
        .filter((el) => el.getBoundingClientRect().right > vw + 1 && !(el.parentElement && el.parentElement.getBoundingClientRect().right > vw + 1))
        .slice(0, 3)
        .map((el) => `${el.tagName.toLowerCase()}.${String(el.className).split(" ").slice(0, 4).join(".")} "${(el.textContent ?? "").trim().slice(0, 30)}"`);
      return { extra, culprits };
    });
    if (overflow) problems.push(`${route} @${width}px: rolagem horizontal de ${overflow.extra}px (${overflow.culprits.join("; ")})`);
    const { violations } = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
    for (const v of violations.filter((x) => x.impact === "serious" || x.impact === "critical")) {
      problems.push(`${route} @${width}px: ${v.id} (${v.impact}) em ${v.nodes.map((n) => n.target.join(" ")).slice(0, 3).join(", ")}`);
    }
  }
  return problems;
}

test("páginas públicas: responsivas e sem violações graves de acessibilidade", async ({ page }) => {
  test.setTimeout(120_000);
  const problems: string[] = [];
  for (const route of publicRoutes) problems.push(...(await check(page, route)));
  expect(problems).toEqual([]);
});

test("páginas autenticadas: responsivas e sem violações graves de acessibilidade", async ({ page }) => {
  test.setTimeout(240_000);
  await page.goto("/cadastro");
  await page.getByLabel("Nome").fill("Pessoa E2E Acessibilidade");
  await page.getByLabel("E-mail").fill(`e2e-a11y-${Date.now()}@teste.local`);
  await page.getByLabel("Senha").fill("senha-e2e-segura-123");
  await page.getByRole("checkbox").check();
  await page.getByRole("button", { name: "Criar conta" }).click();
  await expect(page).toHaveURL(/\/app\/residencias/);

  // Dados mínimos para que listas, tabela, calendário e gráficos tenham conteúdo.
  await page.getByRole("button", { name: "Nova residência" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Casa E2E");
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Casa E2E" })).toBeVisible();
  await page.goto("/app/fornecedores");
  await page.getByRole("button", { name: "Novo fornecedor" }).click();
  await page.getByRole("dialog").getByLabel("Nome").fill("Energia Fictícia com Nome Bem Comprido E2E");
  await page.getByRole("dialog").getByLabel("Categoria padrão").selectOption({ label: "Energia" });
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { name: "Energia Fictícia com Nome Bem Comprido E2E" })).toBeVisible();
  await page.goto("/app/contas/nova");
  await page.getByLabel("Fornecedor").selectOption({ label: "Energia Fictícia com Nome Bem Comprido E2E" });
  await page.getByLabel("Valor (R$)").fill("1.234.567,89");
  const due = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date());
  await page.getByLabel("Vencimento").fill(due);
  await page.getByRole("button", { name: "Salvar e confirmar" }).click();
  await expect(page).toHaveURL(/\/app\/contas\/[0-9a-f-]{36}$/);
  const invoiceRoute = new URL(page.url()).pathname;

  // Gmail conectado (caixa simulada) com uma regra de remetente longa: o cartão completo também é auditado.
  await page.goto("/app/integracoes");
  await page.getByRole("button", { name: "Conectar Gmail" }).click();
  await expect(page).toHaveURL(/gmail=conectado/);
  const rules = page.getByRole("region", { name: "Remetentes autorizados" });
  await rules.getByLabel("E-mail ou domínio do remetente").fill("faturas-e-segundas-vias.mensais@distribuidora-de-energia-ficticia.example");
  await rules.getByLabel("Fornecedor").selectOption({ label: "Energia Fictícia com Nome Bem Comprido E2E" });
  await rules.getByLabel("Palavras no assunto (opcional)").fill("fatura dezembro");
  await rules.getByRole("button", { name: "Adicionar" }).click();
  await expect(rules.getByRole("listitem")).toHaveCount(1);

  // DDA simulado conectado: o cartão completo do provedor também é auditado.
  const dda = page.getByRole("article").filter({ has: page.getByRole("heading", { name: "DDA simulado" }) });
  await dda.getByRole("checkbox", { name: /Autorizo/ }).check();
  await dda.getByRole("button", { name: "Conectar DDA simulado" }).click();
  await expect(dda.getByRole("link", { name: "4 aguardando revisão" })).toBeVisible({ timeout: 45_000 });

  const problems: string[] = [];
  for (const route of [...appRoutes, invoiceRoute]) problems.push(...(await check(page, route)));
  expect(problems).toEqual([]);
});
