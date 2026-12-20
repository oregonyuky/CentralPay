# ADR-0006 — Versões NuGet flutuantes e migrations pendentes (provisória)

**Contexto.** No ambiente em que o código foi gerado, `api.nuget.org` estava bloqueado. Não foi possível consultar versões, restaurar pacotes, compilar as camadas que dependem de EF Core/Identity/xUnit nem gerar a migration inicial. A ERS proíbe fixar versões inventadas.

**Decisão.** Referências com versão flutuante na linha do runtime (`10.*` para EF Core, Npgsql, Identity EF, OpenAPI, Mvc.Testing) e última estável (`*`/`2.*`) para ferramentas de teste, com `RestorePackagesWithLockFile=true`: a primeira restauração fixa as versões exatas em `packages.lock.json`, que deve ser commitado. `dotnet-ef` 10.0.0 no manifesto de ferramentas (roll-forward). A convenção snake_case foi implementada no próprio `AppDbContext` para evitar uma dependência adicional.

**Ações pendentes.** ~~1) `dotnet restore` e commit dos lockfiles; 2) `dotnet ef migrations add InitialCreate` e commit; 3) `dotnet build` (avisos como erro) e `dotnet test`~~ (feitos em 20/12/2026; ver `docs/traceability.md`); 4) trocar versões flutuantes por versões exatas se preferir Central Package Management.
