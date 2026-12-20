# Registro de decisões (ADR)

| ADR | Decisão | Status |
|---|---|---|
| [0001](0001-stack-e-versoes.md) | .NET 10 LTS, Next.js 16, PostgreSQL 16 | Aceita |
| [0002](0002-mesma-origem-cookies-csrf.md) | Mesma origem via rewrite; cookie HttpOnly + antiforgery em cabeçalho | Aceita |
| [0003](0003-sessao-no-servidor.md) | Ticket de sessão armazenado no PostgreSQL | Aceita |
| [0004](0004-isolamento-por-titular.md) | Isolamento por titular em três camadas, incluindo FKs compostas | Aceita |
| [0005](0005-protecao-de-codigos.md) | Códigos de pagamento criptografados, mascarados e revelados com auditoria | Aceita |
| [0006](0006-versoes-nuget-flutuantes.md) | Versões NuGet `10.*` + lockfile; migrations pendentes | Provisória |
| [0007](0007-contratos-de-edicao.md) | PATCH de fatura com substituição completa e rowVersion | Aceita |
| [0008](0008-componentes-acessiveis-proprios.md) | Componentes acessíveis próprios em vez de biblioteca | Aceita (divergência da ERS 9.1) |
| [0009](0009-regras-de-recorrencia.md) | Vencimento na própria competência; pausa não gera retroativo | Aceita (premissa a confirmar) |
| [0010](0010-importacao-cria-rascunho.md) | Upload cria importação + rascunho fora dos totais | Aceita |
