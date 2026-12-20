# ADR-0001 — Stack e versões

**Contexto.** A ERS (9.1) propõe Next.js/TypeScript, ASP.NET Core, PostgreSQL/EF Core e versões LTS/estáveis disponíveis na execução (dezembro de 2026).

**Decisão.** .NET 10 (LTS; o .NET 8 encerrou suporte em 10/11/2026 e o 9 é STS), ASP.NET Core Identity, EF Core 10 + Npgsql, PostgreSQL 16; Next.js 16.5 (App Router), React 19.3, TypeScript 6.0 (o 7.x — reescrita nativa — não foi adotado por compatibilidade com o tooling do Next), Tailwind 4, TanStack Query 5, Recharts 3, Vitest 5, Playwright 1.66. Versões do frontend registradas em `package-lock.json`.

**Consequências.** Monólito modular com API e worker separados; nenhum serviço pago obrigatório; Railway/Vercel são opcionais.
