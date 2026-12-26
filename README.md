# CentralPay — Central de Contas e Pagamentos Domésticos

Aplicação web para centralizar contas domésticas (água, energia, aluguel, internet, condomínio etc.): cadastro manual e importação de documentos, recorrências, dashboard mensal, calendário de vencimentos, lembretes, exportação CSV e **registro manual de pagamento informado**.

> **O MVP não movimenta dinheiro.** Pagamentos são feitos fora da aplicação (banco do titular) e registrados como “Pagamento informado”, nunca como “Confirmado pelo banco”. Da fase 2 já existem a leitura automática de PDFs (sugere vencimento, valor e código na revisão) e a importação de faturas anexadas no Gmail, de remetentes que o titular cadastra. Nos dois casos nada é confirmado sem o titular. Da fase 3 existe a base para consultar boletos registrados (DDA) e faturas de fornecedores, testada só com um DDA simulado: nenhum banco ou fornecedor está contratado, então fora do desenvolvimento ela aparece como indisponível. Iniciação de pagamento (fase 4) continua fora.
>
> “CentralPay” é um nome provisório. Requisitos: [`ERS_CentralPay_v1.0.md`](ERS_CentralPay_v1.0.md).

## Estado desta entrega (leia antes de usar)

| Parte | Situação |
|---|---|
| Frontend (Next.js) | Implementado. **Verificado** em 26/12/2026: `lint`, `typecheck`, 44 testes unitários (Vitest) e `next build` passando. |
| Backend (C#/.NET 10) | Implementado (domínio, casos de uso, API, worker, testes). **Verificado** em 20/12/2026: `dotnet restore` e `dotnet build -c Release` (avisos como erro) passando; `packages.lock.json` commitados. |
| Testes do backend | **Executados** em 26/12/2026 contra PostgreSQL 16: 104/104 unitários e 98/98 de integração passando. |
| Migrations EF Core | `InitialCreate` e as aditivas das fases 2 e 3 (até `Phase3InvoiceProviders`) geradas e commitadas em `backend/src/CentralPay.Infrastructure/Persistence/Migrations`. |
| E2E (Playwright) | **Executado** em 26/12/2026 (desktop e Pixel 7) contra API + worker + PostgreSQL 16 locais: 12 passando. Cobre o fluxo do MVP, rotas privadas, a leitura automática de um PDF fictício, o Gmail com caixa simulada (conectar → remetente → sincronizar → revisar → desconectar), o DDA simulado (consentir → consultar → revisar → confirmar → desconectar) e CT-26: sem rolagem horizontal de 360 a 1440 px e sem violações graves do axe (WCAG A/AA). |
| DDA e APIs de fornecedores (fase 3) | Open Finance pelo acesso pessoal gratuito do Pluggy (faturas de cartão e aviso de conta paga) implementado e testado com respostas gravadas; **chamada real ao Pluggy não executada aqui** (sem credenciais). Base implementada: porta `IInvoiceProvider` com capacidades declaradas, consentimento, consulta só de leitura para a fila de revisão, deduplicação, reconexão e desconexão. **Verificada** em 26/12/2026 com o DDA simulado: 7 testes de integração, 12 de provedor/guarda, 4 de componente e E2E (desktop e celular). **Nenhum parceiro real contratado:** sem ele, a tela mostra "Indisponível". |
| Docker Compose / CI | Escritos, não executados aqui (sem daemon Docker no ambiente de geração). |
| Leitura automática de faturas (fase 2, etapa 2) | Implementada para PDFs com texto: job `import.extract`, sugestões na revisão com origem e confiança, botão “Ler o documento de novo”. **Verificado** com testes unitários, de integração e um upload real no navegador. OCR de imagens/PDFs escaneados está desligado por padrão e não foi testado (ver abaixo). |
| Importação pelo Gmail (fase 2) | Implementada: OAuth com PKCE e escopo de leitura de mensagens, remetentes autorizados ligados a fornecedor, sincronização manual e periódica opt-in, uma importação por anexo, desconexão com revogação. **Verificada** com a caixa simulada (testes de integração, de componente e E2E). **A conexão com uma conta Google real não foi executada** aqui: exige um projeto no Google Cloud (ver abaixo). |

A matriz [`docs/traceability.md`](docs/traceability.md) registra requisito por requisito o que foi implementado e com que evidência. Nada está marcado como “Testado” sem execução real.

## Stack

| Camada | Tecnologia |
|---|---|
| Web | Next.js 16 (App Router), React 19, TypeScript 6, Tailwind CSS 4, TanStack Query, Recharts |
| API | ASP.NET Core 10 (minimal APIs por módulo), ASP.NET Core Identity, cookies + antiforgery |
| Persistência | PostgreSQL 16, Entity Framework Core 10 (Npgsql) |
| Assíncrono | Worker .NET com fila persistente em PostgreSQL (`FOR UPDATE SKIP LOCKED`, lease, backoff) |
| Testes | xUnit, WebApplicationFactory + PostgreSQL real; Vitest + Testing Library; Playwright |
| Infra local | Docker Compose (PostgreSQL, Mailpit, migrate, API, worker, frontend), GitHub Actions |

.NET 10 é o LTS atual (o .NET 8 saiu de suporte em novembro de 2026). Justificativas em [`docs/decisions`](docs/decisions).

## Estrutura

```
backend/   CentralPay.sln · src/{Domain,Application,Infrastructure,Api,Worker} · tests/{UnitTests,IntegrationTests,TestSupport}
frontend/  app/ (rotas) · components/ · features/ · lib/ · tests/{unit,e2e}
docs/      architecture · api · data-dictionary · security · operations · traceability · decisions/
fixtures/synthetic/  somente dados fictícios
```

## Primeira execução (local, sem Docker)

Pré-requisitos: .NET SDK 10, Node.js 22, PostgreSQL 16 e acesso ao NuGet/npm.

```bash
# 1) Banco
createuser -s centralpay && psql -c "ALTER USER centralpay PASSWORD 'centralpay'"
createdb -O centralpay centralpay && createdb -O centralpay centralpay_test

# 2) Backend: restaurar e compilar (a migration InitialCreate já está no repositório)
cd backend
dotnet restore
dotnet tool restore
dotnet build
dotnet test                                  # unitários + integração (usa CENTRALPAY_TEST_DB ou o padrão local)

# 3) API (aplica migrations em Development) e worker
dotnet run --project src/CentralPay.Api      # http://localhost:5080
dotnet run --project src/CentralPay.Worker   # em outro terminal

# 4) Dados de demonstração (opcional, fictícios, bloqueado em produção)
SEED_DEMO_PASSWORD='uma-senha-local-longa' dotnet run --project src/CentralPay.Api -- seed-demo

# 5) Frontend
cd ../frontend && npm ci && npm run dev      # http://localhost:3000
```

`API_INTERNAL_URL` (padrão `http://localhost:5080`) é lido **no build** do Next para o rewrite `/api/v1`; ao mudar o endereço da API, rode `npm run build` novamente (no Docker é um `build-arg`).

Em desenvolvimento, e-mails (recuperação de senha, troca de e-mail) são gravados em `backend/src/CentralPay.Api/data/dev-mailbox/*.eml`.

## Com Docker Compose

```bash
cp .env.example .env      # ajuste as senhas locais
docker compose up --build
```

Serviços: frontend `http://localhost:3000`, API `http://localhost:5080`, Mailpit `http://localhost:8025`, PostgreSQL `localhost:5432`. O serviço `migrate` aplica as migrations antes da API e do worker.

## Comandos de verificação

| Objetivo | Comando |
|---|---|
| Lint frontend | `cd frontend && npm run lint` |
| Tipos frontend | `npm run typecheck` |
| Testes unitários frontend | `npm test` |
| Build frontend | `npm run build` |
| Build backend (avisos = erro) | `cd backend && dotnet build -c Release` |
| Testes backend | `dotnet test` |
| E2E | API, **worker** e frontend rodando, depois `cd frontend && npx playwright test`. Se o Chromium baixado não bater com a versão do Playwright, aponte outro com `PLAYWRIGHT_CHROME_PATH=/caminho/do/chrome`. |

## Leitura automática de faturas (fase 2, etapa 2)

Ao enviar um PDF em **Importações**, o worker lê o texto (PdfPig, sem serviço externo) e propõe vencimento, valor, competência, linha digitável/código de arrecadação, Pix copia e cola, nº do documento e CNPJ do emissor. O rascunho é preenchido só nos campos vazios; valores digitados pelo titular nunca são sobrescritos e nada é confirmado automaticamente. Valor e vencimento lidos do código de barras e do texto são comparados: quando batem, a confiança é “alta”; quando só uma fonte existe ou elas divergem, a tela pede “conferir”. O resumo guardado em `imports.extracted_fields` tem os códigos só mascarados; o código completo fica apenas na fatura, criptografado.

Configuração (seção `Extraction` do `appsettings.json` do Worker, ou variáveis `Extraction__...`):

| Chave | Padrão | Uso |
|---|---|---|
| `MaxPages` | 20 | Acima disso: “páginas demais”. |
| `TimeoutSeconds` | 60 | Tempo máximo de leitura por documento. |
| `Ocr:Enabled` | `false` | Liga OCR para imagens e PDFs sem texto. Requer `tesseract` (com o idioma `por`) e `pdftoppm` (poppler-utils) instalados no host do worker. |
| `Ocr:TesseractPath` / `Ocr:PdftoppmPath` | `tesseract` / `pdftoppm` | Caminhos dos executáveis. |

Com OCR desligado, imagens e PDFs escaneados ficam em revisão com o aviso “sem texto legível” e são preenchidos manualmente.

## Rodar no Windows com um clique

Na raiz do projeto há dois atalhos:

- **`iniciar.cmd`**: dois cliques sobem a API (porta 5080), o worker e o frontend (porta 3000), cada um na sua janela, já com `Development`. O script confere o `.env`, tenta ligar o PostgreSQL, espera a API responder e abre o navegador. Para baixar a versão nova antes (`git pull` + limpeza do cache do Next), rode no terminal `iniciar.cmd atualizar`.
- **`parar.cmd`**: encerra tudo (processos nas portas 5080 e 3000, o worker e as janelas abertas pelo `iniciar`).

Os scripts ficam em `scripts/iniciar.ps1` e `scripts/parar.ps1` e funcionam no PowerShell do Windows sem mudar a política de execução.

## Importação pelo Gmail (fase 2)

Em **Integrações**, o titular conecta o Gmail, cadastra os remetentes das faturas (um endereço, como `faturas@empresa.com.br`, ou um domínio inteiro, como `@empresa.com.br`), liga cada um a um fornecedor e escolhe entre sincronizar quando quiser ou a cada 6 horas. Cada anexo PDF/PNG/JPG desses remetentes vira uma importação em **Importações**, já com fornecedor e categoria e passando pela leitura automática. Nada vira conta sem revisão. Só o anexo, o remetente e a data são guardados; o texto do e-mail não. Decisões e limites em [ADR-0011](docs/decisions/0011-importacao-pelo-gmail.md).

**Sem configurar nada (desenvolvimento):** `appsettings.Development.json` da API e do worker usa `Gmail:Mode=Fake`, uma caixa simulada com uma fatura fictícia de `faturas@agua-ficticia.example` (R$ 98,76) e uma propaganda que não deve ser importada. O botão "Conectar Gmail" volta direto como se você tivesse autorizado. Esse modo é recusado fora de Development.

**Com uma conta Google real:**

1. Em [console.cloud.google.com](https://console.cloud.google.com), crie um projeto e ative a **Gmail API**.
2. Em *Google Auth Platform → Público-alvo*, mantenha **Testing** e adicione o seu e-mail em *Usuários de teste*. Em *Acesso a dados*, adicione os escopos `openid`, `email` e `https://www.googleapis.com/auth/gmail.messages.readonly` (leitura de mensagens; o Google exibe "Ler seus e-mails").
3. Em *Clientes*, crie um **ID do cliente OAuth** do tipo *Aplicativo da Web* com o URI de redirecionamento autorizado `http://localhost:3000/api/v1/integrations/gmail/callback` (em produção, `https://SEU_DOMINIO/api/v1/integrations/gmail/callback`; é a origem do **frontend**, que encaminha `/api/v1` para a API).
4. Guarde as credenciais fora do git. O jeito mais simples em desenvolvimento: copie `.env.example` para `.env`, na raiz do repositório, e troque os valores de `Gmail__ClientId`, `Gmail__ClientSecret` e `Gmail__RedirectUri`. Em Development, a API e o worker leem o `.env`, e o Docker Compose também. O `.env` é ignorado pelo git. **Nunca coloque o segredo no `.env.example`**, porque ele vai para o repositório.

   Outra opção é usar *user-secrets*: a API e o worker compartilham o mesmo `secrets.json`, que fica no seu perfil, fora do repositório. Na pasta `backend`:

   ```bash
   dotnet user-secrets set "Gmail:Mode" "Google" --project src/CentralPay.Api
   ```

   ```bash
   dotnet user-secrets set "Gmail:ClientId" "SEU_CLIENT_ID.apps.googleusercontent.com" --project src/CentralPay.Api
   ```

   ```bash
   dotnet user-secrets set "Gmail:ClientSecret" "SEU_CLIENT_SECRET" --project src/CentralPay.Api
   ```

   ```bash
   dotnet user-secrets set "Gmail:RedirectUri" "http://localhost:3000/api/v1/integrations/gmail/callback" --project src/CentralPay.Api
   ```

   Para voltar à caixa simulada: `dotnet user-secrets clear --project src/CentralPay.Api`. Em produção, use variáveis de ambiente (`Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RedirectUri`, `Gmail__Mode=Google`) ou o cofre de segredos do provedor. O worker só precisa de `ClientId` e `ClientSecret`.
5. Ao iniciar, a API e o worker registram uma linha `Gmail: ...` dizendo o modo e o que falta (nunca os valores). Espere ver `Gmail: Google real configurado` nos dois.

**Problemas comuns na conexão real**

| Sintoma | Causa provável |
|---|---|
| Google mostra `Erro 400: redirect_uri_mismatch` | O URI do passo 3 não é idêntico ao `Gmail:RedirectUri` (porta, `http` vs `https`, barra no fim). |
| Google mostra `Erro 403: access_denied` | O e-mail não está em *Usuários de teste* (passo 2). |
| "O Google não verificou este app" | Esperado em modo *Testing*: clique em *Continuar*. |
| Volta com "O Google recusou a autorização" | `ClientSecret` errado, ou o cliente não é do tipo *Aplicativo da Web*. |
| Volta com "O Google não liberou o acesso contínuo" | O Google não mandou o refresh token. Remova o app em myaccount.google.com/permissions e conecte de novo. |
| Cartão diz "não foi configurada neste servidor" | Falta alguma chave na API (veja a linha `Gmail:` do log). |
| Sincronizar fica em "O Gmail não respondeu…" | O worker está sem `ClientId`/`ClientSecret` (linha `Gmail:` do log do worker) ou sem acesso à internet. |
| Conectado, sincronizou e nada chegou | O remetente cadastrado não é exatamente o do e-mail (abra a mensagem e copie o endereço), a fatura é mais antiga que o período inicial, ou o anexo não é PDF/PNG/JPG (link para baixar não conta). |

| Chave (`Gmail:`) | Padrão | Uso |
|---|---|---|
| `Mode` | `Google` (`Fake` em Development) | `Fake` só é aceito em Development. |
| `Scopes` | `openid email https://www.googleapis.com/auth/gmail.messages.readonly` | Não amplie sem necessidade. |
| `MaxMessagesPerSync` | 50 | Teto de mensagens lidas por execução. |
| `SyncIntervalHours` | 6 | Intervalo da sincronização periódica (quando o titular liga). |
| `TimeoutSeconds` | 30 | Tempo máximo por chamada ao Google. |

Em modo *Testing*, o Google expira a autorização depois de 7 dias; aí a tela pede "Reconectar Gmail". Para abrir a instalação a outras pessoas, o app precisa passar pela verificação do Google: o escopo é restrito e exige avaliação de segurança, porque os anexos ficam guardados no servidor.

## DDA e APIs de fornecedores (fase 3)

Em **Integrações**, cada provedor de faturas desta instalação aparece com o que traz (boletos registrados no CPF, faturas de consumo, linha digitável, PDF), a cobertura e o texto de consentimento. Depois de marcar o consentimento e conectar, as faturas **em aberto** viram importações em **Importações**, já com valor, vencimento, competência e código. Pagas e canceladas ficam de fora, e nada vira conta sem revisão. O CentralPay só consulta: não paga nem altera cobranças. Decisões e limites em [ADR-0012](docs/decisions/0012-provedores-de-faturas.md).

**Sem parceiro (o padrão):** nenhum provedor é registrado e o cartão continua "Indisponível · Fase 3". DDA exige um banco ou instituição de Open Finance contratado. Não há API aberta para pessoa física, e DDA não cobre água, energia e gás (para essas, use o Gmail ou o envio de arquivo).

**Desenvolvimento:** `appsettings.Development.json` da API e do worker liga `Providers:EnableSimulated`, um **DDA simulado** com boletos fictícios do banco 999: por mês, um condomínio (com PDF), uma escola (só dados), um pago e um cancelado. Em qualquer outro ambiente, a inicialização recusa. Não pague esses boletos.

| `Providers:` | Padrão | Observação |
|---|---|---|
| `EnableSimulated` | `false` (`true` em Development) | Só aceito em Development. |
| `InitialDays` | 60 | Período da primeira consulta (por vencimento); o titular muda na tela. |
| `SyncIntervalHours` | 24 | Consulta periódica, quando o titular liga. |
| `MaxBillsPerSync` | 200 | Teto de faturas por consulta. |

### Open Finance pelo Pluggy (gratuito, só os seus dados)

O acesso pessoal do [Pluggy Passport](https://meu.pluggy.ai) é **gratuito para ler os seus próprios dados em uso pessoal**. Ele traz as **faturas dos seus cartões** para a revisão e **avisa quando uma conta em aberto aparece paga no extrato** (o CentralPay compara o código do boleto). Não traz DDA, contas de consumo nem PDF. Decisões em [ADR-0013](docs/decisions/0013-open-finance-pluggy-pessoal.md).

1. Em [meu.pluggy.ai](https://meu.pluggy.ai), entre e conecte seus bancos na **Carteira**. A autorização é feita no app do banco, pelo Open Finance.
2. Em **Acesso via API**, confirme o CPF, crie um time pessoal, selecione as conexões e clique em **Criar acesso**. Copie o **Client ID** e o **Client Secret** (aparece uma vez só e vale 180 dias).
3. Em **Conexões na API**, espere "Disponível na API" e copie o **itemId** de cada banco.
4. No `.env` da raiz (nunca no `.env.example`), preencha:
   ```
   Pluggy__ClientId=...
   Pluggy__ClientSecret=...
   Pluggy__ItemIds=itemId-do-banco-1,itemId-do-banco-2
   Pluggy__OwnerEmail=o-email-da-sua-conta-no-centralpay
   ```
5. Rode `parar.cmd` e depois `iniciar.cmd`. A janela da API mostra `Pluggy: acesso pessoal configurado com N conexão(ões)` (ou quais chaves faltam).
6. Em **Integrações**, aparece **Open Finance (Pluggy)** só para a conta do `OwnerEmail`. Marque o consentimento e conecte.

Desconectar no CentralPay para as consultas, mas **não** revoga no Pluggy: para isso, use Passport → Acesso via API (ou o app do banco). Quando o secret vencer, a tela pede reconexão: gere outro no Passport, atualize o `.env` e reinicie.

Para ligar um parceiro real, implemente `IInvoiceProvider` na Infrastructure e registre a classe. Telas, fila, testes do fluxo e LGPD já funcionam com ele. Antes, porém, são necessários contrato, homologação e revisão jurídica do consentimento (ADR-0012).

## Segurança e privacidade (resumo)

Isolamento por titular em três camadas (consulta explícita, filtro global do EF e FKs compostas `(id, owner_user_id)` no banco); sessão por cookie HttpOnly com ticket no servidor (logout invalida); CSRF por token em cabeçalho; rate limit de login/recuperação; códigos de pagamento criptografados (Data Protection, chaves fora do banco), mascarados e revelados só por ação consciente com auditoria; uploads com validação de assinatura, tamanho e armazenamento privado; CSV com neutralização de fórmulas; logs sem dados sensíveis; token do Gmail e credenciais de provedores de faturas cifrados em propósito próprio, revogados ao desconectar ou excluir a conta e fora da exportação. Detalhes em [`docs/security.md`](docs/security.md).

## Fora do escopo do MVP

Pagamento real, carteira, custódia, captura de senhas bancárias, scraping de portais, outros provedores de e-mail além do Gmail, consulta real a bancos/Open Finance (sem parceiro contratado), iniciação de pagamento (fase 4), compartilhamento de residência e pagamentos parciais.
