# ADR-0003 — Sessão armazenada no servidor

**Contexto.** RF-003 exige “encerrar sessão invalidando a sessão no servidor”. Cookies de autenticação do ASP.NET são autossuficientes: apagar o cookie no cliente não invalida uma cópia capturada.

**Decisão.** `ITicketStore` próprio (`DbTicketStore`) grava o ticket protegido por Data Protection em `auth_sessions`; o cookie carrega só o identificador. Logout remove a linha; troca/redefinição de senha e pedido de exclusão removem todas as sessões do usuário. O security stamp é revalidado a cada 5 minutos.

**Consequências.** Uma consulta por requisição autenticada; habilita a gestão de sessões ativas (RF-007) no futuro.
