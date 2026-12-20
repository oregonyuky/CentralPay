# ADR-0002 — Mesma origem, cookies e CSRF

**Decisão.** O navegador acessa somente a origem do frontend; o Next reescreve `/api/v1/*` para a API (`API_INTERNAL_URL`). A sessão usa cookie `cp.session` HttpOnly, SameSite=Lax, Secure em produção. Toda escrita exige `X-CSRF-TOKEN` (ASP.NET Antiforgery, cookie `cp.csrf` SameSite=Strict), obtido em `GET /auth/csrf` e renovado após login/logout (o token é vinculado à identidade). O cliente renova e repete uma vez ao receber `CSRF_INVALIDO`.

**Alternativas.** JWT em `localStorage` (exposto a XSS) e CORS entre domínios (cookies de terceiros, mais superfície) foram descartados.

**Consequências.** Rate limit por IP depende de `X-Forwarded-For`; confiar somente em proxies conhecidos (`ReverseProxy:KnownProxies`) ou rede privada do Compose.
