# Segurança e privacidade

## Modelo de ameaças (ERS 13.1) e controles

| Ameaça | Controles implementados |
|---|---|
| Vazamento entre usuários | Filtro explícito por `owner_user_id` em todos os casos de uso; filtro global do EF por titular (worker usa escopo de sistema explícito); FKs compostas `(id, owner_user_id)`; recursos alheios respondem 404; testes de acesso cruzado (CT-02). |
| Conta comprometida | Hash adaptativo do Identity, senha mínima de 10 caracteres, lockout (5 tentativas/15 min), rate limit por IP em login/cadastro/recuperação, mensagens genéricas, sessão invalidada no servidor, troca de senha encerra todas as sessões, reautenticação para exportar/excluir. MFA é RF-007 (fase 2). |
| Alteração de QR/código, recibo falso, fornecedor fraudulento | Validação estrutural (DV/CRC) sem afirmar legitimidade; aviso explícito antes de copiar; valor esperado e fornecedor exibidos; divergência de valor sinalizada; “Pagamento informado” nunca é rotulado como confirmado; origem de cada alteração no histórico. |
| Phishing por link | Website do fornecedor somente HTTPS, cadastrado pelo titular, aberto com confirmação de saída e `rel="noopener noreferrer"`; links extraídos de faturas não são usados; servidor nunca acessa URLs fornecidas (sem SSRF). |
| CSRF / sessão | Cookie HttpOnly + SameSite=Lax + Secure (produção); antiforgery com token em cabeçalho em todas as escritas; mesma origem via rewrite (sem CORS). |
| Injeção / XSS | EF Core parametrizado (SQL bruto apenas com interpolação parametrizada); React escapa saída; sem `dangerouslySetInnerHTML`; cabeçalhos `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`. |
| Upload malicioso | Allowlist PDF/JPG/PNG, assinatura binária conferida com a extensão, limite de 10 MB (configurável) no Kestrel, no multipart e na leitura; nome sanitizado; chave de armazenamento aleatória; fora de diretórios públicos; download só após autorização, como `attachment`. Antimalware: **não configurado** (registrado em `scan_state`); avaliar antes de produção. Nada é executado ou interpretado no MVP (sem OCR). |
| Replay/duplicidade | Idempotency-Key, índices únicos (quitação ativa, previsão por competência, notificações, jobs), `xmin` como concorrência otimista. |
| Job duplicado | `unique_key` + `FOR UPDATE SKIP LOCKED` + lease; geradores idempotentes por restrição única. |
| Exfiltração por CSV | Somente dados do titular e filtros escolhidos; fórmulas neutralizadas; códigos de pagamento não exportados. |
| Logs com dados sensíveis | Logs estruturados sem corpo de requisição, sem códigos, tokens ou e-mails; falhas de job registram apenas o tipo da exceção; e-mails de desenvolvimento não são logados. |

## Dados sensíveis

- **Códigos de pagamento** (linha digitável, Pix): criptografados com Data Protection; mascarados em listas, detalhes, exportações e eventos; revelados somente em `POST /payment-code/reveal` (fatura ABERTA, código válido), com evento auditável sem o conteúdo.
- **Chaves**: diretório configurável (`DataProtection:KeysPath`), fora do banco e do git. Em produção, montar volume/segredo gerenciado e considerar proteção das chaves com KMS/certificado (`ProtectKeysWith*`). Rotação automática de 90 dias do Data Protection.
- **Referência de cliente/unidade consumidora**: mascarada nas listagens, visível ao editar.
- **Gmail (fase 2)**: só o refresh token é guardado, cifrado com Data Protection em propósito próprio (`CentralPay.IntegrationTokens.v1`); nunca em logs, respostas da API ou exportação. OAuth com PKCE (S256) e `state` de uso único (hash no banco, 10 min, preso ao titular). Escopo `gmail.messages.readonly`. E-mail é conteúdo não confiável: corpo e links não são lidos; anexos passam pela mesma validação do upload; remetente exato conferido localmente; DMARC reprovado pelo Gmail impede o download; a revisão avisa que remetentes podem ser falsificados. Desconectar e excluir a conta revogam o acesso no Google. Decisões em ADR-0011.
- **Provedores de faturas (fase 3)**: só leitura (a porta não paga nem altera cobranças). Consentimento explícito antes de conectar. A credencial do provedor é cifrada no mesmo propósito do token do Gmail e fica fora de respostas, logs e exportação. Dados do provedor são tratados como não confiáveis: limites de tamanho e valor, linha digitável só se válida (e cifrada), PDF com a mesma inspeção do upload, tudo para revisão. Revogação ao desconectar ou excluir a conta. O DDA simulado é recusado fora de Development. Decisões em ADR-0012.
- **Open Finance pelo Pluggy (acesso pessoal)**: Client ID/Secret só no `.env`/user-secrets. O secret vai apenas no corpo do `POST /auth`, e a `apiKey` fica só em memória. O provedor é restrito ao e-mail configurado e falha fechado. Respostas do Pluggy nunca vão para logs e IDs são validados antes de entrar em URL. O aviso de conta paga não altera a conta nem registra pagamento, e o código não aparece na notificação. Os dados bancários passam pela Pluggy, um terceiro (avisado no consentimento e na política). Decisões em ADR-0013.
- Não coletamos CPF, endereço completo, senhas bancárias nem códigos de autenticação.

## Privacidade (LGPD — validar juridicamente antes de operação real)

- Aviso de privacidade em `/politica-de-privacidade` (texto-base) e aceite registrado (`policy_accepted_at`, `policy_version`).
- Exportação (JSON, expira em 7 dias) e exclusão definitiva com reautenticação; exclusão bloqueia o login imediatamente e o worker remove dados, arquivos e conta (cascata). Nenhum registro com dados pessoais é mantido após a exclusão.
- Retenção inicial proposta: temporários ≤ 24 h, idempotência 24 h, logs operacionais 30 dias (configurar no coletor), exportações 7 dias. Backups precisam de ciclo e propagação de exclusão definidos (operations.md).

## Pendências antes de produção

Revisão jurídica/LGPD; antimalware de uploads (inclui anexos do Gmail); verificação do app no Google (escopo restrito) antes de liberar o Gmail fora do modo de teste; MFA (RF-007); proteção das chaves com KMS; WAF/rate limit na borda; análise independente de segurança; política de retenção de logs no provedor; confirmação de e-mail obrigatória (hoje o cadastro com e-mail existente responde com mensagem neutra, o que reduz mas não elimina enumeração).
