# ADR-0004 — Isolamento por titular

**Decisão.** Três camadas: (1) todo caso de uso filtra por `owner_user_id` do usuário autenticado e responde 404 para recursos alheios; (2) filtro global do EF (`IsSystemScope || owner_user_id = @scopeOwner`) — requisições anônimas não enxergam nada e somente worker/migrations/seed usam escopo de sistema explícito; (3) no banco, chaves alternativas `(id, owner_user_id)` e FKs compostas entre entidades privadas, tornando impossível relacionar recursos de titulares diferentes.

**Alternativa.** Row-Level Security do PostgreSQL: mais forte, mas exige propagar o titular por sessão de conexão; reavaliar se houver acesso direto ao banco por outros serviços.
