# Especificação de Requisitos de Software (ERS)
## CentralPay — Central de Contas e Pagamentos Domésticos

| Campo | Informação |
|---|---|
| Versão | 1.0 |
| Data | 20/12/2026 |
| Proponente | Felipe Akio Nishimura |
| Estado | Proposta para implementação e validação |
| Público | Desenvolvedores, arquitetos, testadores e agentes de desenvolvimento (Claude) |
| Plataforma | Aplicação web responsiva, preparada para evolução |
| Idioma | Português brasileiro |
| Moeda | BRL (R$) |

> **Orientação de uso:** anexar este arquivo ao agente de desenvolvimento como a fonte de requisitos do projeto. Os requisitos são numerados para facilitar a implementação e a rastreabilidade. CentralPay é um nome provisório, não uma marca registrada verificada.

---

## 1. Introdução

### 1.1 Propósito

Desenvolver uma aplicação que centralize o gerenciamento das obrigações financeiras domésticas, eliminando a necessidade de acessar individualmente diferentes portais para descobrir valores, datas de vencimento e informações necessárias para pagamento. O sistema deverá permitir importar faturas, organizá-las, acompanhar sua situação e registrar pagamentos.

A evolução do produto deverá admitir pagamento iniciado pela própria plataforma, mediante integração autorizada, sem armazenar credenciais bancárias nem custodiar recursos. O MVP não movimentará dinheiro.

### 1.2 Problema

Uma pessoa pode receber despesas de água, energia, aluguel, internet, gás, condomínio e outros serviços por e-mail, PDF, portal ou cobrança bancária. As informações ficam dispersas, tornando difícil verificar vencimentos e evitar atrasos ou duplicidade de pagamento.

### 1.3 Objetivo geral

Consolidar contas em uma interface única, confiável e intuitiva, com rastreabilidade de origem, gestão mensal, alertas e progressiva automatização da obtenção e do pagamento de faturas.

### 1.4 Objetivos específicos

- Organizar despesas por residência, fornecedor, categoria e competência mensal.
- Permitir cadastro manual e importação de PDF e imagens.
- Identificar, extrair e validar dados de cobrança antes de confirmar uma fatura.
- Apresentar pendências, atrasos, valores pagos e saldo a pagar.
- Permitir copiar código de pagamento validado estruturalmente e registrar quitação manual.
- Automatizar a importação de mensagens de e-mail autorizadas.
- Permitir integração futura com provedores autorizados de pagamentos, DDA e APIs de fornecedores, de acordo com disponibilidade e contratos.
- Proteger dados pessoais e financeiros e distinguir sempre simulação, declaração do usuário e confirmação efetiva de pagamento.

### 1.5 Glossário

| Termo | Definição |
|---|---|
| Fatura | Obrigação individual referente a um serviço ou cobrança, com valor e vencimento. |
| Competência | Mês/ano ao qual a despesa pertence, independente de quando foi paga. |
| Fornecedor | Prestador de serviço ou credor cadastrado pelo usuário. |
| Residência | Unidade de organização financeira; não exige endereço completo. |
| OCR | Reconhecimento de caracteres em documentos digitalizados. |
| Linha digitável | Representação numérica utilizada em pagamentos, sujeita às regras do padrão aplicável. |
| DDA | Apresentação eletrônica de boletos registrados; não equivale a débito automático e não é universal. |
| Open Finance | Ecossistema regulado de compartilhamento e serviços financeiros mediante consentimento. |
| Pix Automático | Modalidade de pagamento recorrente com autorização prévia, quando ofertada pelo recebedor. |
| Conciliação | Associação de registros de pagamentos com evidências de quitação. |
| MVP | Versão mínima funcional, sem pagamento bancário real. |
| Idempotência | Propriedade que impede que requisições repetidas criem efeitos duplicados. |

## 2. Escopo e fases

### 2.1 Prioridades

- **M (Must):** necessário para a entrega do respectivo estágio.
- **S (Should):** importante; implementar após os M, sem bloquear a etapa inicial.
- **C (Could):** melhoria opcional.
- **F (Future):** evolução condicionada a validação técnica, comercial e regulatória.

### 2.2 Entregas incrementais

| Fase | Escopo | Condição para conclusão |
|---|---|---|
| 1 — MVP | Autenticação, residências, fornecedores, categorias, faturas, recorrência, dashboard, filtros, histórico, lembretes internos, importação manual e registro de pagamento | Fluxo ponta a ponta funcionando com PostgreSQL real, testes e dados fictícios. Nenhuma movimentação. |
| 2 — Automação | Extração de documentos, Gmail opcional, fila de revisão, notificações por e-mail, deduplicação | Conectores opt-in, tratamento de falhas, testes com arquivos sintéticos e modo mock. |
| 3 — Integrações | Provedores de faturas, DDA e Open Finance para consulta quando contratualmente disponíveis | APIs e permissões confirmadas, ambiente de homologação, avaliação de riscos. |
| 4 — Pagamentos | Iniciação por parceiro autorizado, confirmação, conciliação e recorrência autorizada | Homologação, aprovação explícita do responsável, controles de fraude, auditoria e revisão de privacidade/regulatória. |

O MVP pode oferecer a interface visual de pagamento, mas somente para copiar dados, abrir canais oficiais, registrar quitação declarada ou simular uma integração em ambiente de demonstração. Nunca apresentar pagamento simulado como real.

### 2.3 Fora do escopo inicial

- Carteira digital, armazenamento de saldo ou conta bancária própria.
- Emissão de crédito, empréstimos, cartões ou investimento.
- Pagamento mediante transferência para a conta da CentralPay.
- Captura de senha de banco, senha de concessionária ou automação que contorne autenticação, CAPTCHA ou restrições de acesso.
- Garantia de integração com qualquer concessionária ou instituição sem documentação, permissão e contrato.
- Marketplace, aplicativo nativo, divisão financeira entre moradores, previsão por ML e comercialização; são possíveis evoluções.
- Pagamento de tributos e multas no MVP.

### 2.4 Premissas e restrições

- Aplicação brasileira, BRL, datas de vencimento como datas civis e fuso padrão America/Sao_Paulo.
- Valores de exemplo são fictícios; não usar contas reais em seeds, testes ou ambientes públicos.
- Usuário é responsável por revisar valor, beneficiário e vencimento.
- Redutores de escopo são preferíveis a integrações falsas.
- O desenho é inicialmente para uso pessoal, mas o isolamento de dados é obrigatório desde a primeira versão; o compartilhamento de residência é futuro.
- Integrações externas podem ser pagas e exigir aprovação de acesso, verificação OAuth ou contratos. Não assumir gratuidade nem disponibilidade.
- Este documento propõe decisões técnicas; confirmação jurídica/regulatória e escolha de provedores são pendentes antes da produção com dados reais ou pagamentos.

## 3. Usuários e autorização

| Ator | Permissões |
|---|---|
| Visitante | Tela inicial, cadastro, login, recuperação de conta e políticas. |
| Titular autenticado | Gerencia exclusivamente suas residências, categorias, fornecedores, faturas, documentos, pagamentos declarados, integrações e preferências. |
| Worker | Executa tarefas de importação e lembrete em escopo explicitamente atribuído; sem acesso geral interativo. |
| Administrador operacional (futuro) | Saúde da aplicação e métricas técnicas, sem acesso indiscriminado a documentos financeiros; suporte excepcional deve ser auditado e autorizado. |
| Provedor externo | Interage somente pelo adaptador e contrato correspondente. Não é um usuário da interface. |

Não criar painel administrativo amplo no MVP. Toda autorização deverá ser verificada no backend. Ocultar controles na UI não constitui controle de acesso. Usuário A não pode consultar, alterar, exportar ou baixar arquivos do usuário B usando IDs conhecidos.

## 4. Requisitos funcionais

Cada requisito contém identificador, fase/prioridade, comportamento verificável. Os requisitos futuros não devem ser tratados como funcionalidades já implementadas.

### 4.1 Conta, autenticação e preferências

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-001 | 1/M | Cadastrar usuário com nome, e-mail único normalizado e senha, validando dados e registrando aceite da política aplicável. |
| RF-002 | 1/M | Autenticar por e-mail e senha, manter sessão segura e exibir erro genérico para credenciais inválidas. |
| RF-003 | 1/M | Encerrar sessão invalidando a sessão no servidor; autenticação obrigatória em todas as rotas privadas. |
| RF-004 | 1/M | Oferecer recuperação de senha por token de uso único, com validade definida; no ambiente local usar caixa de e-mail de desenvolvimento, sem vazar tokens em logs de produção. |
| RF-005 | 1/M | Editar nome, fuso e preferências pessoais; troca de e-mail ou senha exige verificação apropriada. |
| RF-006 | 1/M | Permitir solicitar exportação de dados e exclusão de conta com reautenticação, confirmação e registro do estado da solicitação. |
| RF-007 | 2/S | Disponibilizar autenticação multifator e gestão de sessões ativas. Para pagamentos reais, reautenticação e controles fortes são requisitos de produção. |

### 4.2 Organização de despesas

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-008 | 1/M | Criar, consultar, atualizar e arquivar residências com nome e endereço opcional; permitir uma residência padrão. |
| RF-009 | 1/M | Disponibilizar categorias iniciais: Água, Energia, Aluguel, Internet, Condomínio, Gás, Telefonia, Assinaturas, Outros. |
| RF-010 | 1/M | Criar, renomear e arquivar categorias próprias; categorias associadas a registros históricos não podem ser removidas de forma destrutiva. |
| RF-011 | 1/M | Cadastrar fornecedor com nome, categoria padrão, identificação de cliente/unidade consumidora opcional e endereço de website oficial opcional. |
| RF-012 | 1/M | Consultar, editar, pesquisar e arquivar fornecedores sem apagar faturas associadas. |
| RF-013 | 1/M | Permitir filtrar contas por residência, categoria e fornecedor, inclusive no dashboard. |

### 4.3 Faturas e recorrência

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-014 | 1/M | Cadastrar fatura manual com residência, fornecedor, categoria, descrição, competência, vencimento, valor e origem. |
| RF-015 | 1/M | Aceitar emissão, número de documento, linha digitável, Pix copia e cola, observações e anexo opcional; não exigir código para despesas pagas por transferência ou dinheiro. |
| RF-016 | 1/M | Validar campos, datas, moeda, valor positivo, vínculos pertencentes ao titular e formato dos códigos quando informados. |
| RF-017 | 1/M | Listar faturas com paginação, ordenação por vencimento/valor/data de criação, busca por descrição/fornecedor e filtros de mês, estado e origem. |
| RF-018 | 1/M | Apresentar detalhes, valor original, vencimento, origem, observações, anexos e histórico de eventos da fatura. |
| RF-019 | 1/M | Editar faturas em aberto; após registro de quitação, dados financeiros ficam bloqueados até correção do registro com trilha de auditoria. |
| RF-020 | 1/M | Cancelar fatura não quitada mediante confirmação e motivo; manter histórico e excluí-la dos totais ativos. |
| RF-021 | 1/M | Exibir faturas vencidas com destaque e impedir que status calculado de atraso substitua histórico de quitação. |
| RF-022 | 1/M | Configurar recorrência mensal com fornecedor, residência, categoria, descrição, dia nominal de vencimento e tipo de valor FIXO ou VARIÁVEL. |
| RF-023 | 1/M | Gerar fatura prevista de forma idempotente por recorrência e competência; caso o mês não tenha o dia nominal, usar o último dia do mês. |
| RF-024 | 1/M | Permitir pausa e retomada da recorrência sem apagar faturas existentes; editar modelo afeta somente futuras gerações. |
| RF-025 | 1/M | Para valor variável, criar previsão sem valor confirmado e exigir preenchimento/revisão antes de entrar nos totais a pagar. Para valor fixo, permitir confirmar a fatura prevista manualmente; nunca inventar código de pagamento. |
| RF-026 | 1/M | Detectar duplicatas exatas e sinalizar possíveis duplicatas por fornecedor, residência, valor, vencimento e competência. Não apagar ou mesclar automaticamente cobranças semelhantes. |
| RF-027 | 1/S | Permitir arquivar ou duplicar fatura em aberto como novo rascunho, sem reutilizar código de cobrança, evidência de pagamento ou identidade externa. |

### 4.4 Importação e extração documental

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-028 | 1/M | Anexar PDF, JPG, JPEG ou PNG de até 10 MB (configurável), validando conteúdo real e extensão, armazenamento privado e autorização de download. |
| RF-029 | 1/M | Permitir importar documento para criar uma fatura em rascunho, preencher campos manualmente, revisar e confirmar; o upload isolado não cria uma conta a pagar. |
| RF-030 | 1/M | Exibir nome, tamanho, data e origem do anexo; permitir remoção autorizada conforme as regras de retenção. |
| RF-031 | 2/M | Extrair texto de PDF nativo; quando necessário, executar OCR local/isolado para imagens e PDFs digitalizados. |
| RF-032 | 2/M | Propor campos: fornecedor, competência, vencimento, valor, número do documento e códigos, registrando fonte e nível de confiança quando tecnicamente disponível. Campo desconhecido permanece vazio. |
| RF-033 | 2/M | Submeter toda extração a uma tela de revisão que exibe documento e campos propostos. Não confirmar automaticamente valores ou beneficiários. |
| RF-034 | 2/M | Manter fila de importações: recebido, processando, revisão, concluído, duplicado ou falha; permitir reprocessamento idempotente e correção manual. |
| RF-035 | 2/M | Detectar documento repetido por hash em escopo do titular; lidar com PDF protegido, corrompido ou ilegível sem interromper demais tarefas. |
| RF-036 | 2/S | Implementar adaptadores de extração por tipo de fornecedor e fallback genérico; dados de treinamento e fixtures devem ser fictícios ou devidamente anonimizados. |

### 4.5 Integração com e-mail

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-037 | 2/M | Conectar Gmail por OAuth 2.0 mediante ação expressa do usuário, com escopo mínimo compatível e tela que explica quais dados serão acessados. |
| RF-038 | 2/M | Permitir configurar remetentes permitidos, termos e período de busca; processar somente mensagens/anexos que correspondam aos filtros. |
| RF-039 | 2/M | Importar PDFs e imagens pertinentes, preservando origem e identificador externo. Não baixar toda a caixa de entrada nem executar conteúdo/links do e-mail. |
| RF-040 | 2/M | Permitir sincronização manual e periódica opt-in, com cursor, limites, backoff e deduplicação por mensagem/anexo. |
| RF-041 | 2/M | Mostrar estado da conexão, última sincronização, quantidade importada e erros acionáveis; falha de autorização exige reconectar. |
| RF-042 | 2/M | Desconectar e revogar acesso quando suportado, remover tokens locais, cancelar novas sincronizações e oferecer opção de excluir dados importados conforme política. |

Implementar primeiro conector mock. Conector Gmail real só quando houver credenciais OAuth próprias, configuração segura e verificação dos requisitos de acesso a dados da Google.

### 4.6 Pagamentos — MVP e evolução

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-043 | 1/M | Exibir opções de pagamento compatíveis com os dados existentes: copiar linha digitável, copiar Pix, acessar website oficial previamente cadastrado ou registrar pagamento externo. |
| RF-044 | 1/M | Validar estrutura e dígitos verificadores quando aplicáveis; distinguir boleto bancário de arrecadação de concessionárias. Para Pix, verificar estrutura/CRC quando aplicável, sem afirmar autenticidade ou titularidade do recebedor. |
| RF-045 | 1/M | Antes de copiar código, mostrar valor e fornecedor esperados, advertindo para conferir dados no banco. Se código for inválido, bloquear ação e permitir correção. |
| RF-046 | 1/M | Registrar quitação integral declarada pelo titular, com data, método, valor e comprovante opcional; apresentar rótulo “Pagamento informado”, e não “Confirmado pelo banco”. |
| RF-047 | 1/M | Permitir corrigir ou estornar o registro declarado mediante motivo e confirmação, preservando valores e eventos anteriores no histórico. Estorno aqui não reverte transação bancária. |
| RF-048 | 1/M | Proteger contra duplicidade de quitação: uma fatura só pode possuir um registro ativo de quitação integral no MVP; pagamentos parciais ficam fora do escopo. |
| RF-049 | 1/S | Selecionar várias faturas e apresentar resumo com total, vencimentos e ações disponíveis; cada cobrança continua independente. Não criar um Pix único nem prometer execução em lote. |
| RF-050 | 2/S | Disponibilizar ambiente de demonstração de pagamento mock, com confirmação simulada explicitamente marcada, isolada de dados e saldo reais. |
| RF-051 | 3/F | Consultar faturas via APIs oficiais de fornecedores e DDA por parceiro, quando permitido; normalizar dados sem assumir cobertura universal. |
| RF-052 | 4/F | Conectar instituição/provedor autorizado por fluxo oficial de consentimento e autenticação, sem coletar senha bancária. |
| RF-053 | 4/F | Criar intenção de pagamento individual com chave de idempotência, valor, fatura, método, credor esperado, vencimento e conta escolhida. |
| RF-054 | 4/F | Apresentar confirmação final e obter autorização conforme o provedor; impedir execução não autorizada e validar novamente dados do credor e valor em caso de mudança. |
| RF-055 | 4/F | Receber retorno autenticado/consultar estado no provedor; validar assinatura, origem, timestamp, replay, referência, valor e identidade da intenção. |
| RF-056 | 4/F | Atualizar quitação somente após evidência confiável; estados incertos devem permanecer em processamento ou conciliação, nunca disparar pagamento novo sem verificar o anterior. |
| RF-057 | 4/F | Permitir consultar comprovante do parceiro, identificar falhas, cancelamentos, expirados e reversões. Não prometer cancelamento de pagamento concluído. |
| RF-058 | 4/F | Suportar Pix Automático ou outros mecanismos recorrentes apenas quando o recebedor/provedor suportar, mediante autorização explícita e controles de limites, suspensão e revogação. |
| RF-059 | 4/F | Exigir revisão e aprovação humanas para ativar produção; a aplicação não deve atuar como instituição financeira por conta própria. |

### 4.7 Dashboard, alertas e relatórios

| ID | Fase/Prioridade | Requisito |
|---|---|---|
| RF-060 | 1/M | Apresentar mês selecionável, total das faturas efetivas, valor pago, saldo a pagar, quantidade de vencidas e próximos vencimentos. |
| RF-061 | 1/M | Exibir gráficos por categoria e evolução mensal (últimos seis meses), permitindo acesso à lista correspondente e estados vazios. |
| RF-062 | 1/M | Exibir lista das próximas contas de 7 dias corridos e atrasadas, com link ao detalhe. |
| RF-063 | 1/M | Apresentar calendário mensal de vencimentos, com interação para abrir as contas de uma data. |
| RF-064 | 1/M | Oferecer central de notificações internas para vencimento, atraso e revisão pendente; configurar períodos de antecedência padrão 7, 3 e 1 dias. |
| RF-065 | 1/M | Lembretes não se repetem para a mesma fatura/regra/data; não avisar sobre faturas quitadas, canceladas ou sem vencimento confirmado. |
| RF-066 | 1/M | Exportar CSV de faturas conforme filtros, com valores e datas documentados, neutralizando fórmulas perigosas nas células de texto. |
| RF-067 | 2/S | Enviar alertas por e-mail mediante opção do titular, sem incluir códigos de pagamento ou documentos sensíveis; permitir desativação. |
| RF-068 | 2/S | Comparar valores de fatura de mesmo fornecedor e residência com meses anteriores, indicando ausência de histórico; alertar aumento percentual configurável sem rotular automaticamente fraude. |
| RF-069 | 3/C | Disponibilizar relatório PDF mensal e previsão de despesas, distinguindo valores estimados dos confirmados. |
| RF-070 | 1/M | Exibir e permitir consultar histórico de ações relevantes e origem de uma alteração em cada conta. |

## 5. Regras de negócio

| ID | Regra |
|---|---|
| RN-01 | Cada recurso privado pertence a um único titular; relacionamentos precisam ter o mesmo titular. |
| RN-02 | Valores monetários usarão decimal com duas casas, ou centavos inteiros no domínio; nunca float/double para cálculos financeiros. |
| RN-03 | A moeda suportada é BRL. Datas civis de vencimento/competência não são convertidas para UTC; timestamps de eventos são em UTC e exibidos no fuso escolhido. |
| RN-04 | Uma fatura efetiva só pode ser confirmada com valor maior que zero, vencimento, competência, categoria, residência e fornecedor válidos. |
| RN-05 | Competência não é automaticamente alterada quando vence ou é paga em outro mês. |
| RN-06 | Estado persistido da fatura: RASCUNHO, PREVISTA, ABERTA, QUITADA_INFORMADA, QUITADA_CONFIRMADA (futuro), CANCELADA. Estados de atraso e “vence hoje” são derivados da data local e de ABERTA. |
| RN-07 | Atrasada quando ABERTA e vencimento anterior à data local atual. Vence hoje é uma conta ABERTA com data igual à atual. |
| RN-08 | RASCUNHO e PREVISTA não compõem totais efetivos; previsões são seção separada. CANCELADA não compõe totais. |
| RN-09 | Total do mês = soma do valor da fatura ABERTA + QUITADA_INFORMADA + QUITADA_CONFIRMADA, da competência e filtro ativos. Pago = soma dos valores das faturas quitadas; pendente = total - pago. Quitação informada e confirmada devem ser discriminadas quando coexistirem. |
| RN-10 | No MVP, quitação integral declarada deve ter valor igual ao valor vigente da fatura. Se o valor efetivamente cobrado divergir por juros/desconto, revisar a fatura com motivo antes de registrar. Registrar diferença em histórico, não estimar juros automaticamente. |
| RN-11 | Uma fatura quitada não pode ser marcada como cancelada sem reverter o registro declarado; confirmação externa só muda com evidência externa de reversão. |
| RN-12 | Códigos extraídos não são autorização de pagamento. Validação sintática também não garante que o credor seja legítimo. |
| RN-13 | Duplicidade exata (identidade de origem confiável ou hash) impede novo registro idêntico de importação; similaridade heurística gera aviso com opção revisada de confirmar cobrança distinta. |
| RN-14 | Recorrência gera no máximo uma previsão por competência e modelo. Se dia 31 não existir, usar o último dia, preservando o dia nominal no modelo. |
| RN-15 | Importação de fatura real deve oferecer associação à previsão correspondente; ao confirmar, preencher a previsão ou criar fatura distinta após revisão, sem contar duas vezes. |
| RN-16 | Arquivamento de residência, fornecedor ou categoria impede novos vínculos, preservando histórico e filtros para registros antigos. |
| RN-17 | Exclusão de conta/dados segue retenção configurada e obrigações aplicáveis. Não manter dados pessoais indefinidamente apenas porque há auditoria. |
| RN-18 | Pagamentos em lote, se evoluídos, são operações individuais; sucesso parcial deve ser visível e não repetir cobranças quitadas. |
| RN-19 | Ao editar simultaneamente fatura, utilizar controle de concorrência otimista e retornar conflito, evitando sobrescrever alterações. |
| RN-20 | Nenhuma função de pagamento real fica ativa por variável de ambiente isoladamente: requer provedor homologado, ambiente controlado, aprovação formal e procedimento de habilitação documentado. |

### 5.1 Máquina de estados de fatura

- RASCUNHO -> ABERTA (confirmação válida) ou CANCELADA.
- PREVISTA -> ABERTA (revisão e confirmação) ou CANCELADA.
- ABERTA -> QUITADA_INFORMADA (registro manual), CANCELADA (com motivo), QUITADA_CONFIRMADA (futuro, com evidência externa).
- QUITADA_INFORMADA -> ABERTA (correção/estorno de registro manual auditado).
- QUITADA_CONFIRMADA -> ABERTA (futuro, somente reversão comprovada).
- Atrasada não é estado persistido; calculada conforme RN-07.
- CANCELADA é estado terminal; recuperação exige criação de novo rascunho ou fluxo futuro explícito.

### 5.2 Máquina de estados de intenção de pagamento (somente futura)

CRIADA -> AGUARDANDO_AUTORIZACAO -> PROCESSANDO -> CONFIRMADA.
Alternativas: EXPIRADA, CANCELADA, FALHA_DEFINITIVA, INCERTA/EM_CONCILIACAO e REVERTIDA quando comprovada. Eventos externos podem chegar fora de ordem; impedir regressão indevida e consultar estado autoritativo. Não retry automático de intenção incerta.

## 6. Casos de uso essenciais

| Caso | Ator e pré-condição | Fluxo principal | Alternativas e pós-condição |
|---|---|---|---|
| UC-01 — Cadastro/login | Visitante | Preenche cadastro, autentica e inicia a primeira residência. | E-mail duplicado ou credenciais inválidas: resposta segura. Sessão criada somente após validação. |
| UC-02 — Nova conta | Titular autenticado | Abre Contas > Nova conta, escolhe residência/fornecedor, informa dados, revisa, confirma. | Validação ou duplicidade: sinalizar; manter rascunho. Conta válida aparece no dashboard. |
| UC-03 — Importação manual | Titular autenticado | Envia documento, visualiza, preenche campos, confirma. | Arquivo inválido: rejeitar. Documento repetido: oferecer registro existente. |
| UC-04 — Registrar pagamento | Titular; conta ABERTA | Confere fatura, paga fora do sistema, informa data/método/valor, confirma registro. | Valor divergente ou duplicidade: bloquear e explicar. Estado QUITADA_INFORMADA. |
| UC-05 — Recorrência | Titular autenticado | Define cobrança mensal, dia nominal e tipo de valor; sistema gera previsão. | Repetição de job não gera outra previsão. Alterar modelo não afeta histórico. |
| UC-06 — Acompanhar vencimentos | Titular autenticado | Seleciona competência e residência, consulta lista e calendário, abre conta vencida. | Sem dados: estado vazio acionável. |
| UC-07 — Conectar e-mail (fase 2) | Titular, OAuth configurado | Autoriza, define filtros, inicia sincronização, revisa faturas propostas. | Consentimento negado/revogado: não sincronizar; dados existentes seguem política. |
| UC-08 — Iniciar pagamento (fase 4) | Titular; conta ABERTA, parceiro homologado | Confere credor/valor, autoriza no fluxo oficial, acompanha confirmação. | Falha ou retorno incerto: não marcar como pago nem reenviar automaticamente. |
| UC-09 — Exportar dados | Titular autenticado | Define filtros, solicita CSV, baixa por rota autenticada. | Exportação só contém dados próprios e filtros escolhidos. |
| UC-10 — Corrigir registro | Titular; quitação informada | Abre histórico, justifica correção, confirma. | Conta volta a ABERTA e totais são atualizados atomicamente. |

## 7. Páginas e experiência do usuário

### 7.1 Mapa de navegação

/login, /cadastro, /recuperar-senha, /redefinir-senha;
 /app/dashboard, /app/contas, /app/contas/nova, /app/contas/:id;
 /app/calendario, /app/recorrencias, /app/fornecedores, /app/categorias, /app/residencias;
 /app/importacoes, /app/notificacoes, /app/relatorios, /app/configuracoes, /app/integracoes.

Rotas futuras devem ficar ocultas ou declaradas indisponíveis, jamais expor fluxo financeiro falso.

### 7.2 Diretrizes visuais

- Design original de gestão financeira doméstica. Fundo claro neutro, verde petróleo como ação primária (ex.: #176B57), tipografia legível e contraste acessível. Dark mode opcional.
- Menu lateral em desktop e navegação compacta em mobile. Cabeçalho com competência, residência e perfil.
- Dashboard: cards com total, pago e pendente; gráfico horizontal de categorias, barras de evolução mensal, vencimentos próximos e botão Nova conta.
- Lista: tabela em desktop e cards no celular. Colunas: fornecedor, categoria, competência, vencimento, valor, situação e ações.
- Detalhe: dados principais, código mascarado com botão copiar, documento, histórico, origem e registro de pagamento; status sempre textual além de cor.
- Formulários com feedback inline, navegação por teclado, mensagens de erro acionáveis, confirmação em ações destrutivas e estados de carregamento.
- Separar rascunhos, previsões, efetivas e canceladas; mostrar informação de origem e momento da última atualização de integrações.
- Evitar telas decorativas sem função. Todos os botões devem funcionar ou estar explicitamente desabilitados com motivo.

### 7.3 Exemplo de cenário do mês (dados fictícios)

| Fornecedor | Valor | Situação |
|---|---:|---|
| Água | R$ 110,40 | Aberta |
| Energia elétrica | R$ 300,00 | Aberta |
| Aluguel | R$ 1.000,00 | Aberta |
| Internet | R$ 120,00 | Aberta |
| Condomínio | R$ 150,00 | Quitada informada |
| Total | R$ 1.680,40 | R$ 150,00 pagos / R$ 1.530,40 pendentes |

## 8. Requisitos não funcionais

As metas abaixo são critérios propostos de teste para MVP, não garantias de SLA.

| ID | Categoria | Requisito e medida |
|---|---|---|
| RNF-01 | Segurança | Usar HTTPS em produção; segredos fora do git, configuração por ambiente; cookies HttpOnly, Secure em produção, SameSite e controle CSRF para autenticação por cookie. |
| RNF-02 | Segurança | Preferir ASP.NET Core Identity; hash adaptativo de senhas pela biblioteca; tokens com expiração e uso único; rate limit de login/recuperação e proteção contra enumeração. |
| RNF-03 | Autorização | Aplicar escopo por titular em todas as consultas/alterações; testar acesso cruzado a IDs, arquivos e exports. |
| RNF-04 | Segurança | Validar entradas no servidor, ORM parametrizado, proteção contra injeção, XSS, abuso de uploads, SSRF e redirecionamentos arbitrários. |
| RNF-05 | Segurança | PDFs/imagens tratados como conteúdo não confiável; limite de CPU/tempo/memória, validação de assinatura do formato, antimalware/isolamento conforme risco; nunca executar macros ou scripts anexos. |
| RNF-06 | Privacidade | Minimizar dados; não exigir CPF/endereço completo; ocultar referências identificadoras por padrão; não persistir credenciais bancárias. |
| RNF-07 | Privacidade | Tokens OAuth criptografados com chave gerenciada fora do banco, acesso mínimo e revogação. Não registrar segredos, faturas completas, Pix ou linhas digitáveis em logs. |
| RNF-08 | LGPD | Disponibilizar aviso de privacidade, finalidade, canal de contato, exportação/exclusão e registro de operações; validar bases legais e políticas antes da operação real. |
| RNF-09 | Usabilidade | Interface pt-BR, moeda e datas locais, responsiva de 360 px a 1440 px, sem scroll horizontal não intencional; testar em desktop e mobile. |
| RNF-10 | Acessibilidade | Meta WCAG 2.2 AA para fluxos principais; labels, teclado, foco visível, contraste suficiente e feedback não exclusivo por cor. |
| RNF-11 | Desempenho | Com 50 sessões concorrentes de teste e 1.000 faturas por titular, p95 de leitura de lista/dashboard <= 1 s e escrita <= 1,5 s, excluindo upload e integrações externas; documentar ambiente e resultados. |
| RNF-12 | Desempenho | Paginação no servidor (padrão 20, máximo 100), índices por titular/competência/situação, consultas agregadas sem N+1. |
| RNF-13 | Resiliência | Importações assíncronas com retry limitado e backoff, fila persistente, timeout e estado explicitamente recuperável; pagamentos incertos NÃO são tratados como jobs comuns de retry. |
| RNF-14 | Integridade | Atualizações de fatura, registro de quitação e evento auditável devem usar transação; constraints e concorrência garantem consistência e idempotência. |
| RNF-15 | Observabilidade | Logs estruturados, request ID, health checks e métricas de erros/latência/jobs; sanitizar metadados pessoais. |
| RNF-16 | Backup | Backups diários e teste de restauração documentado para dados e anexos; metas iniciais propostas de RPO 24h/RTO 4h se suportadas pelo plano contratado. |
| RNF-17 | Manutenibilidade | Separação de domínio, aplicação e infraestrutura; lint, formatação, testes automatizados, migrations e README. Interfaces de conectores com implementações mock. |
| RNF-18 | Portabilidade | Ambiente local reproduzível via Docker Compose, CI em GitHub Actions; sem dependência obrigatória de API paga no MVP. |
| RNF-19 | Compatibilidade | Navegadores modernos Chrome, Edge, Firefox e Safari; testar versões recentes quando disponíveis. |
| RNF-20 | Segurança operacional | Ambiente dev/test/prod separado; análise de dependências, scan de segredos, atualização de bibliotecas, plano de incidentes e revisão antes de produção. |
| RNF-21 | Confiabilidade financeira | Não declarar pago por sucesso HTTP, OCR ou clique; distinguir estado manual, mock e confirmado. Nunca repetir operação financeira incerta sem conciliação. |
| RNF-22 | Qualidade | Testar 100% das regras críticas de dinheiro, autorização, estados e idempotência; cobertura de linhas do domínio/aplicação como meta >= 80%, sem substituir testes relevantes. |

## 9. Arquitetura proposta

### 9.1 Stack escolhida

| Componente | Tecnologia proposta |
|---|---|
| Web | Next.js, TypeScript, React, Tailwind CSS e biblioteca de componentes acessíveis |
| API | C# / ASP.NET Core, controllers ou endpoints REST organizados por módulo |
| Persistência | PostgreSQL, Entity Framework Core e migrations |
| Autenticação | ASP.NET Core Identity, sessão por cookie seguro e antiforgery |
| Trabalho assíncrono | Worker .NET, tabela de jobs persistente no PostgreSQL; agendamento configurável |
| Extração futura | Python, biblioteca de PDF e Tesseract OCR como serviço isolado |
| Gráficos | Recharts ou alternativa acessível |
| Anexos | Volume privado local no desenvolvimento; armazenamento privado compatível com S3 em produção, via interface |
| CI/CD | GitHub Actions, Docker, PostgreSQL |
| Deploy sugerido | Railway para API, worker e PostgreSQL; Vercel para frontend se arquitetura de origem permitir. Preferir mesma origem via proxy/rewrite seguro para cookies. |

Escolher versões LTS/estáveis compatíveis disponíveis na execução, registrar versões exatas no README e lockfiles; não fixar versões inventadas. Caso exista repositório, examinar estrutura e dependências antes de alterar. Stack não deve mudar sem justificar. MVP deve rodar localmente, independentemente de Railway/Vercel.

Arquitetura: monólito modular, não microserviços prematuros. OCR isolado somente na fase 2. Separar API de worker quando isso melhorar execução sem multiplicar infraestrutura desnecessariamente.

### 9.2 Diagrama de contexto

```mermaid
flowchart TB
    U[Titular] --> W[Aplicação web]
    W --> A[API CentralPay]
    A --> D[(PostgreSQL)]
    A --> S[Armazenamento privado]
    A --> J[Fila persistente]
    J --> K[Worker]
    K --> D
    K --> S
    K -. Fase 2 .-> O[OCR isolado]
    K -. OAuth autorizado - fase 2 .-> G[Gmail]
    A -. Fases 3 e 4 .-> P[Parceiro autorizado / APIs oficiais]
    P -. Retornos autenticados - fase 4 .-> A
```

### 9.3 Organização sugerida do repositório

```text
centralpay/
  README.md
  ERS_CentralPay_v1.0.md
  .env.example
  .gitignore
  docker-compose.yml
  .github/workflows/ci.yml
  docs/
    architecture.md
    decisions/
    api.md
    data-dictionary.md
    security.md
    operations.md
    traceability.md
  backend/
    CentralPay.sln
    src/
      CentralPay.Domain/
      CentralPay.Application/
      CentralPay.Infrastructure/
      CentralPay.Api/
      CentralPay.Worker/
    tests/
      CentralPay.UnitTests/
      CentralPay.IntegrationTests/
  frontend/
    app/
    components/
    features/
    lib/
    tests/
    package.json
  services/
    extraction/        # fase 2, não é necessário no MVP
  fixtures/
    synthetic/        # exclusivamente dados fictícios
```

- Domain: entidades, value objects, invariantes e transições.
- Application: casos de uso, DTOs, validação e portas/interfaces.
- Infrastructure: EF Core, conectores, armazenamento, serviços de e-mail e jobs.
- API: autenticação, endpoints, autorização, mapeamento de erros.
- Worker: tarefas persistentes com escopo, retry e controle de concorrência.
- Frontend: componentes por domínio, tipos de API, cache/invalidação e formulários; servidor permanece fonte de verdade.

### 9.4 Portas de integração

- IDocumentStorage: armazenar, abrir, excluir e obter metadados de documento autorizado.
- IEmailConnector (fase 2): autorizar, sincronizar, desconectar; mock por padrão.
- IInvoiceExtractor (fase 2): retornar candidatos de campos, origem e confiança; sem confirmar faturas.
- IInvoiceProvider (fase 3): listar faturas, obter detalhes, suportar capacidades declaradas.
- IPaymentProvider (fase 4): criar intenção, consultar, verificar retorno e obter recibo; implementar mock isolado quando necessário.
- IClock: fonte de tempo injetável para testes.
- INotificationSender: notificação interna e, futuramente, e-mail.

Não adicionar um pacote de geração de Pix/boletos como se ele processasse pagamentos. Não simular APIs não existentes em produção.

## 10. Modelo de dados relacional

### 10.1 Convenções

- UUID como identificador (exceto quando o esquema interno de Identity exigir outro tipo; documentar).
- Toda entidade privada inclui owner_user_id, FK para usuário, obrigatório e indexado. Estruturar constraints compostas para garantir que FKs entre entidades privadas pertençam ao mesmo titular, ou mecanismo equivalente verificável com testes.
- created_at e updated_at: timestamptz; created_by quando necessário.
- Valores: numeric(14,2), precisão documentada; competência em DATE com dia 1 e check constraint; vencimento em DATE.
- Enums persistidos com validação; campos state sensíveis alterados apenas por casos de uso.
- Conteúdo de arquivo fica em armazenamento privado, nunca dentro de URL pública.
- Evitar soft-delete indiscriminado; estados de arquivamento e retenção explícitos.
- Dados de integração futura e mock devem ser distinguíveis por environment/mode.

### 10.2 Dicionário de dados

| Tabela | Campos principais (além de id/owner/timestamps quando aplicável) |
|---|---|
| users / Identity | name, normalized_email (unique), password_hash gerido pela biblioteca, timezone, email_confirmed, account_status. |
| residences | name, address_optional, archived_at, is_default; titular tem no máximo uma padrão ativa. |
| categories | name, color_optional, icon_optional, archived_at; unique por titular e nome normalizado ativo. |
| suppliers | name, category_id, customer_reference_optional, official_website_optional, archived_at. |
| recurring_rules | residence_id, supplier_id, category_id, description, nominal_due_day (1–31), amount_type, fixed_amount nullable, start_month, end_month nullable, active, next_generation_month. |
| invoices | residence_id, supplier_id, category_id, recurring_rule_id nullable, description, competence, issue_date nullable, due_date nullable, amount nullable, currency, state, source, external_document_number nullable, payment_line protected nullable, pix_payload protected nullable, notes, row_version. Datas e valor podem ser nulos somente em rascunhos/previsões conforme RN-04. |
| documents | invoice_id nullable, import_id nullable, original_name, storage_key, mime_type, size_bytes, sha256, purpose (INVOICE/RECEIPT), scan_state, deletion_at nullable. |
| payment_records | invoice_id, amount, paid_on, method, evidence_document_id nullable, origin (MANUAL/PROVIDER), state (ACTIVE/REVERSED), declared_by, reversed_at nullable, reversal_reason nullable. Índice único parcial para ACTIVE por invoice_id. |
| invoice_events | invoice_id, actor_type, actor_id nullable, event_type, reason nullable, metadata redigidos, occurred_at; trilha append-only lógica. |
| notifications | invoice_id nullable, kind, title, message mínima, scheduled_for, read_at, delivered_at, dedupe_key. |
| notification_preferences | owner_user_id unique, days_before, in_app_enabled, email_enabled. |
| imports | source, status, external_message_id nullable, external_attachment_id nullable, source_scope, sha256 nullable, error_code nullable, invoice_id nullable, document_id nullable, extracted_fields (fase 2) redigíveis. |
| jobs | type, payload mínimo com IDs, status, run_at, attempts, max_attempts, lease_until nullable, last_error_code nullable, unique_key. Jobs globais têm escopo de serviço explícito; não usar dados privados como texto de log. |
| integrations (fase 2+) | type, status, external_account_reference, encrypted_tokens, token_expiry, scopes, filters, consent_at, disconnected_at, last_sync_at, cursor. |
| payment_intents (fase 4) | invoice_id, integration_id, amount, status, mode, idempotency_key, provider_reference, expected_payee_reference, authorized_at, confirmed_at, error_code nullable. |
| provider_events (fase 4) | integration_id, external_event_id, intent_id nullable, verification_state, received_at, digest; não guardar payload sensível além do necessário. |
| privacy_requests | type (EXPORT/DELETE), status, requested_at, resolved_at nullable, reason_code nullable. |

Se o sistema de documentos/importações apresentar dependência circular, criar primeiro um registro e fazer o vínculo em transação posterior, ou adotar relação única bem definida. Não duplicar arquivos por referência.

### 10.3 Relacionamentos ER (núcleo)

```mermaid
erDiagram
    USER ||--o{ RESIDENCE : possui
    USER ||--o{ CATEGORY : define
    USER ||--o{ SUPPLIER : cadastra
    CATEGORY ||--o{ SUPPLIER : classifica
    RESIDENCE ||--o{ INVOICE : agrega
    CATEGORY ||--o{ INVOICE : classifica
    SUPPLIER ||--o{ INVOICE : emite
    RESIDENCE ||--o{ RECURRING_RULE : organiza
    SUPPLIER ||--o{ RECURRING_RULE : referencia
    CATEGORY ||--o{ RECURRING_RULE : classifica
    RECURRING_RULE o|--o{ INVOICE : gera
    INVOICE o|--o{ DOCUMENT : anexa
    INVOICE ||--o{ PAYMENT_RECORD : registra
    INVOICE ||--o{ INVOICE_EVENT : historico
    INVOICE o|--o{ NOTIFICATION : alerta
    USER ||--o{ IMPORT : solicita
    USER ||--o{ INTEGRATION : conecta
    INVOICE ||--o{ PAYMENT_INTENT : inicia
    INTEGRATION ||--o{ PAYMENT_INTENT : processa
```

### 10.4 Índices e constraints mínimos

- invoices(owner_user_id, competence, state), invoices(owner_user_id, due_date), invoices(owner_user_id, supplier_id).
- unique parcial em invoices(owner_user_id, recurring_rule_id, competence) quando rule não nulo.
- unique parcial em imports(owner_user_id, source_scope, external_message_id, external_attachment_id) para identificadores não nulos.
- Hash de documento por titular e propósito para deduplicação; não deduplicar usuário A com usuário B nem revelar existência cruzada.
- unique em notifications(owner_user_id, dedupe_key).
- unique em jobs(unique_key) com escopo definido; reprocessamento controlado do job existente.
- unique em payment_intents(integration_id, idempotency_key) e provider_events(integration_id, external_event_id), fase 4.
- Check amount positivo quando informado; código de moeda BRL; dia nominal 1–31; competência no primeiro dia; vínculos de residência, fornecedor e categoria exigidos para confirmar.
- Índices separados não substituem FKs/constraints de titularidade.

## 11. Contratos REST

Base: /api/v1. JSON UTF-8. OpenAPI documentado. Sem expor entidades EF diretamente.

### 11.1 Endpoints do MVP

| Método | Rota | Função |
|---|---|---|
| POST | /auth/register | Cadastro |
| POST | /auth/login | Sessão |
| POST | /auth/logout | Encerrar sessão |
| GET | /auth/me | Perfil atual |
| POST | /auth/forgot-password | Solicitar recuperação |
| POST | /auth/reset-password | Redefinir senha |
| PATCH | /profile | Atualizar perfil |
| GET, POST | /residences | Listagem/criação |
| GET, PATCH | /residences/{id} | Detalhe/edição |
| POST | /residences/{id}/archive | Arquivamento |
| GET, POST | /categories | Listagem/criação |
| PATCH | /categories/{id} | Edição |
| POST | /categories/{id}/archive | Arquivamento |
| GET, POST | /suppliers | Listagem/criação |
| GET, PATCH | /suppliers/{id} | Detalhe/edição |
| POST | /suppliers/{id}/archive | Arquivamento |
| GET, POST | /invoices | Filtros/criação |
| GET, PATCH | /invoices/{id} | Detalhe/edição |
| POST | /invoices/{id}/confirm | Confirmar rascunho/previsão |
| POST | /invoices/{id}/cancel | Cancelar com motivo |
| GET | /invoices/{id}/events | Histórico |
| POST | /invoices/{id}/payments/manual | Registrar quitação informada |
| POST | /invoices/{id}/payments/{paymentId}/reverse-record | Corrigir registro manual |
| GET, POST | /invoices/{id}/documents | Listar/anexar |
| GET | /documents/{id}/download | Download autorizado |
| DELETE | /documents/{id} | Remoção autorizada |
| GET, POST | /recurrences | Listar/criar modelo |
| GET, PATCH | /recurrences/{id} | Consultar/editar modelo |
| POST | /recurrences/{id}/pause | Pausar |
| POST | /recurrences/{id}/resume | Retomar |
| GET, POST | /imports | Fila de documentos/importar manualmente |
| GET | /imports/{id} | Detalhe |
| POST | /imports/{id}/confirm | Criar ou confirmar fatura após revisão |
| GET | /dashboard?month=YYYY-MM&residenceId=... | Indicadores e gráficos |
| GET | /calendar?month=YYYY-MM&residenceId=... | Vencimentos |
| GET | /notifications | Listagem |
| POST | /notifications/{id}/read | Marcar lida |
| GET, PATCH | /notification-preferences | Preferências |
| GET | /reports/invoices.csv | Exportação filtrada |
| GET, POST | /privacy/requests | Consultar/solicitar exportação ou exclusão |

### 11.2 Endpoints condicionados às fases futuras

- Fase 2: GET /integrations; POST /integrations/gmail/connect; GET /integrations/gmail/callback; POST /integrations/{id}/sync; POST /integrations/{id}/disconnect; POST /imports/{id}/retry.
- Fase 3: conectores específicos contratados, com endpoints internos normalizados e operações de consulta.
- Fase 4: POST /payment-intents; GET /payment-intents/{id}; POST /payment-intents/{id}/authorize (fluxo do parceiro); POST /webhooks/payments/{provider} (autenticação independente de sessão); GET /payment-intents/{id}/receipt. Sem rota de bypass de autorização.

### 11.3 Exemplo de criação

POST /api/v1/invoices

```json
{
  "residenceId": "UUID-DA-RESIDENCIA",
  "supplierId": "UUID-DO-FORNECEDOR",
  "categoryId": "UUID-DA-CATEGORIA",
  "description": "Energia elétrica - dezembro",
  "competence": "2026-12",
  "dueDate": "2026-12-23",
  "amount": "300.00",
  "currency": "BRL",
  "source": "MANUAL",
  "state": "RASCUNHO"
}
```

UUIDs acima são placeholders, não dados de teste prontos. O backend deriva titular e origem permitida do contexto; não aceita ownerUserId, estado quitado ou origem de confirmação externa definidos por clientes. Valor monetário pode ser transportado como string decimal canônica para evitar perda de precisão no JavaScript. Confirmar via endpoint específico.

Resposta HTTP 201 com id real, state, rowVersion e campos permitidos. Suportar If-Match/ETag ou rowVersion nos PATCH. Para situações de concorrência retornar 409 ou 412 conforme contrato escolhido e documentado.

### 11.4 Erros e paginação

- 200/201/204 sucesso conforme operação; 400 dados inválidos; 401 sem autenticação; 403 operação proibida; 404 recurso não encontrado/inacessível; 409 conflitos de domínio/idempotência; 413 upload acima do limite; 415 tipo inválido; 422 regra semântica quando adotado; 429 rate limit; 503 indisponibilidade.
- Erros RFC Problem Details, com code estável, message pt-BR, fieldErrors e traceId, sem stack trace/segredos.
- Lista com items, page, pageSize, totalItems, totalPages. Ordenação e filtros definidos em allowlist.
- Upload via multipart/form-data com limite e proteção CSRF; confirmar autorização antes de disponibilizar download.
- Idempotency-Key em operações suscetíveis a duplicação (especialmente confirmação e registro); mesmo escopo/chave/payload retorna resultado consistente, payload diferente retorna conflito; proteger também com constraints e transação.

## 12. Processos assíncronos e integrações

### 12.1 Jobs MVP

- Gerar recorrências quando chegar a competência configurada, usando IClock e controle de idempotência.
- Gerar alertas diários segundo o fuso do titular.
- Processar solicitações de exportação/remoção e limpeza de temporários segundo política.
- Worker recupera jobs após falha com lease e número máximo de tentativas; escala horizontal não duplica efeitos. Permitir execução determinística em testes.

### 12.2 Pipeline de importação (fase 2)

1. Buscar mensagens filtradas e autorizadas, sem interpretar instruções contidas em anexos.
2. Validar tipo/tamanho e hash, colocar documento em armazenamento privado.
3. Extrair texto; OCR é fallback. Timeout por documento e máximo de páginas configurável, inicialmente 20 páginas.
4. Normalizar campos, validar estrutura e registrar candidatos; preservar números como strings para manter zeros iniciais.
5. Detectar duplicidade, relacionar possível fornecedor e previsão por revisão.
6. Exibir tela lado a lado para o usuário confirmar; origem fica rastreável.
7. Confirmar fatura transacionalmente.

O texto do documento deve ser tratado como dado não confiável. Não permitir que conteúdo de uma fatura acione ferramentas, mande dados a terceiros ou gere pagamentos. Se usar LLM futuramente, exigir consentimento e revisão de privacidade, minimizar dados e validar saídas com schema; extração determinística local é preferida.

### 12.3 Integrações financeiras (fase 3/4)

Avaliar cada fornecedor e parceiro por capacidade de consultar contas, formatos de cobrança, cobertura de concessionárias, acesso para pessoa física, documentação, custos, consentimentos, sandbox, homologação, eventos e tratamento de dados.

Pagamento Pix, boleto bancário e arrecadação são capacidades distintas. Não presumir que uma API de Pix também pague boletos ou contas de consumo. O projeto somente habilitará meios contratados e homologados.

A CentralPay não receberá recursos para posterior repasse no desenho proposto. Iniciação por parceiro autorizado, quando disponível, deve manter prestação financeira, autenticação e autorização no fluxo oficial. DDA pode complementar a descoberta de boletos registrados, mas não substitui fontes de contas de serviços públicos. Pix Automático depende de oferta do recebedor e consentimento.

## 13. Segurança, privacidade e governança

### 13.1 Controles obrigatórios

- Modelar ameaças: vazamento entre usuários, conta comprometida, alteração de QR/código, recibo falso, phishing por link, webhook falso, replay, upload malicioso, job duplicado, fornecedor fraudulento e indisponibilidade.
- Limitar links de website a HTTPS válido, não executar requisição arbitrária servidor-side a URLs fornecidas pelo usuário, e indicar explicitamente saída para site externo. Não confiar em link extraído de fatura.
- Mascarar dados de pagamento na listagem; cópia é ação consciente do usuário.
- Persistir dados de pagamento sensíveis com proteção apropriada; criptografia de disco e TLS. Chaves e segredos gerenciados e rotacionáveis.
- Autorização por titular inclusive para documentos, relatórios e jobs. URLs assinadas, se usadas, de curta validade e emitidas somente após autorização.
- Tokens OAuth e dados de recuperação nunca expostos à UI; usar state/PKCE e validação de redirecionamento conforme provedor.
- Webhooks futuros exigem validação criptográfica, proteção de replay, reconciliar divergências e registrar IDs sem dados sensíveis.
- Política de privacidade explica dados, finalidade, compartilhamento, retenção, canais e direitos. Política de retenção inicial a validar: temporários até 24h; logs operacionais sem dados sensíveis por 30 dias; anexos/faturas enquanto necessários ao uso e conforme exclusão; backups com ciclo definido e exclusão propagada. Validar requisitos legais e contratuais antes de produção.
- Fazer registro de atividades e avaliação de riscos; identificar controlador/operadores conforme operação concreta; instituir procedimento de incidentes e avaliação de comunicação com assessoria responsável.

### 13.2 Checklist de saída de pagamentos mock

- Provedor e capacidades verificados documentalmente.
- Minuta contratual e análise regulatória/privacidade concluídas pelo responsável.
- Sandbox testado inclusive retorno rejeitado, duplicado, atrasado e fora de ordem.
- MFA/reauth e controles de fraude aprovados.
- Testes independentes de segurança e idempotência.
- Plano de incidentes, conciliação e suporte operacional.
- Aprovação expressa de Felipe/responsável antes de usar credenciais de produção.

## 14. Estratégia de testes e critérios de aceite

### 14.1 Matriz de cenários mínimos

| ID | RF/RN/RNF | Cenário e resultado esperado |
|---|---|---|
| CT-01 | RF-001–004 | Cadastrar, entrar, sair e recuperar senha; token expirado/reutilizado rejeitado; sessão encerrada não acessa API. |
| CT-02 | RN-01/RNF-03 | Usuário B tenta GET/PATCH/download/CSV com IDs de A: nenhum dado de A retornado nem alterado. |
| CT-03 | RF-014–016/RN-04 | Confirmar fatura de R$ 300,00 com campos válidos: ABERTA; valor zero, negativo ou data inválida: erro de campo, sem efeito. |
| CT-04 | RF-017 | Com 45 contas, listar 20 por página e aplicar filtro de residência/mês/estado; totalItems consistente. |
| CT-05 | RF-019/RN-19 | Dois editores leem mesma versão, primeiro edita, segundo recebe conflito. |
| CT-06 | RF-020/RN-08 | Cancelar conta aberta com motivo: histórico preservado e total reduzido; sem motivo rejeitar. |
| CT-07 | RN-07 | Conta ABERTA ontem aparece atrasada, hoje aparece vence hoje, amanhã não atrasada; quitada nunca atrasada. |
| CT-08 | RF-022–025/RN-14 | Regra dia 31 gera 28/02/2027 e 31/03/2027; em fevereiro bissexto, 29/02; repetição do job não duplica. |
| CT-09 | RF-025/RN-08 | Previsão variável sem valor fica fora de total; após revisão vira ABERTA. |
| CT-10 | RF-026/RN-13 | Mesmo anexo/origem é identificado como duplicado; cobrança semelhante não é eliminada automaticamente. |
| CT-11 | RF-028/RNF-05 | PDF válido aceito; arquivo executável renomeado como PDF, arquivo acima do limite ou imagem inválida rejeitados. |
| CT-12 | RF-029/RN-04 | Upload cria rascunho, não altera total; confirmação completa altera total uma vez. |
| CT-13 | RF-044–045/RN-12 | Código estruturalmente inválido não pode ser copiado pela ação de pagamento; válido mostra aviso de conferência. |
| CT-14 | RF-046/RN-10 | Registrar pagamento informado de R$ 300,00: status correto, valor pendente reduz em R$ 300,00; sem chamada a parceiro. |
| CT-15 | RF-048/RNF-14 | Duas quitações concorrentes da mesma fatura geram no máximo um registro ativo; não duplicam total. |
| CT-16 | RF-047/RN-11 | Corrigir registro declarado com motivo: fatura ABERTA, histórico anterior preservado, totais revertidos. |
| CT-17 | RF-060/RN-09 | Seed da seção 7.3: total R$ 1.680,40; pago R$ 150,00; pendente R$ 1.530,40. Previsões/canceladas não alteram resultado. |
| CT-18 | RF-064–065 | Jobs de alerta executados duas vezes não duplicam notificação; quitar conta cancela futuros alertas. |
| CT-19 | RF-066 | CSV respeita filtro e titular; texto iniciado por fórmula não executa como fórmula ao abrir. |
| CT-20 | RF-006 | Solicitar exportação/exclusão reautenticado; fluxo audita estado e respeita escopo e retenção. |
| CT-21 | RF-010/012/RN-16 | Fornecedor/categoria arquivados não aparecem como opção de novo vínculo, mas histórico permanece legível. |
| CT-22 | RF-037–042 | Fase 2: autorização concedida/negada/revogada, duplicidade e falha de cursor com conector mock; revogação impede novos jobs. |
| CT-23 | RF-031–035 | Fase 2: documento digitalizado, campo faltante e PDF corrompido geram revisão ou falha recuperável, sem pagamento nem fatura confirmada. |
| CT-24 | RF-053–056 | Fase 4: mesma intenção repetida, retorno falso/replay/fora de ordem e valor divergente são rejeitados ou reconciliados, nunca pagam duas vezes. |
| CT-25 | RF-055–059 | Fase 4: resposta incerta permanece em conciliação; produção sem homologação e aprovação não executa pagamento. |
| CT-26 | RNF-09–10 | Abrir fluxo de nova conta, dashboard e detalhe em 360 px e desktop, navegar por teclado e verificar contraste/labels. |
| CT-27 | RNF-11–12 | Teste de carga reproduzível com dados sintéticos, relatar p95 e ambiente. Se meta não atingida, documentar e corrigir gargalos. |
| CT-28 | RNF-16 | Restaurar backup de teste e verificar contagem, integridade e vínculo de anexos. |
| CT-29 | RF-070/RN-19 | Alterações de valor, confirmação, cancelamento e quitação geram evento auditável sem expor códigos/segredos. |
| CT-30 | RNF-01/04/20 | CSRF, rate limit, inputs maliciosos, scan de segredos e dependências; vulnerabilidades críticas precisam de correção antes de implantar. |

### 14.2 Camadas de teste

- Unitários: regras monetárias, estados, cálculos, vencimentos, recorrência, deduplicação, validadores de código e permissões de casos de uso.
- Integração: PostgreSQL real descartável (ex.: Testcontainers), migrations, RLS/constraints se adotadas, transações, API, autenticação, concorrência e armazenamento.
- Frontend: validação de formulário, filtros, estados vazios, acessibilidade e mensagens de erro.
- E2E (Playwright ou equivalente): cadastro/login -> residência -> fornecedor -> conta -> confirmação -> dashboard -> pagamento informado -> correção -> exportação.
- Contrato: OpenAPI e adaptadores mock; não depender de credenciais externas em CI.
- Teste de carga e recuperação: executar e reportar resultados em ambiente documentado.

### 14.3 Definition of Done do MVP

- RF fase 1/M implementados, RF fase 1/S tratados conforme prioridade; qualquer lacuna enumerada explicitamente.
- Migrações executáveis partindo de banco vazio.
- Docker Compose inicia dependências e aplicação com instruções verificáveis.
- Fluxo E2E executado contra dados fictícios.
- Testes críticos passam e relatório de execução identifica comandos, quantidade de testes e falhas reais.
- Sem chaves, senhas de produção ou dados pessoais em commit; .env.example com valores não secretos.
- Frontend utiliza API real do MVP; não usar localStorage como banco, nem dados estáticos como única fonte.
- Documentação atualizada, incluindo ERS, arquitetura, API, decisões e matriz RF -> testes.
- Sem pagamento real; funcionalidades futuras indisponíveis claramente indicadas.
- Revisão visual desktop/mobile e correção de erros de navegação e layout.

## 15. Implantação e operação

- Desenvolvimento: Docker Compose com Postgres, API, frontend, worker e serviço local de e-mail de desenvolvimento se necessário; instruções para iniciar cada componente e rodar migrations.
- Teste: base isolada por execução; fixtures sintéticas; mocks para serviços externos.
- Produção: deploy sugerido Railway (API/worker/PostgreSQL), frontend Vercel ou mesmo domínio/proxy; armazenar anexos em serviço privado com persistência. Não depender de disco efêmero do deploy.
- Configuração: DATABASE_URL ou connection string, origens permitidas, chaves de sessão/criptografia, limites de anexos, configurações de worker e SMTP; não incluir segredo real no .env.example.
- Migrations: tarefa controlada de release, backup antes de alterações destrutivas, rollback/forward fix documentado.
- Health endpoints públicos apenas com status mínimo; métricas e diagnósticos restritos.
- Feature flags para EXTRACTION_ENABLED, EMAIL_SYNC_ENABLED, PAYMENT_MOCK_ENABLED; pagamento real não implementado no MVP e protegido por processo adicional de liberação nas fases futuras.
- Custos: avaliar planos de hospedagem, banco, arquivos, envio de e-mail, OCR e parceiro financeiro antes de implantação; não assumir valores/limites atuais sem consultar documentação.

## 16. Riscos, decisões e validações pendentes

| Risco | Mitigação |
|---|---|
| Concessionárias não oferecem APIs acessíveis | Importação manual, e-mail, OCR revisado e integração somente com APIs permitidas. |
| DDA não cobre contas de consumo | Complementar com fontes de faturas, não prometer centralização universal. |
| OCR lê valor incorreto | Revisão obrigatória, validação estrutural e indicadores de confiança. |
| Pagamento duplicado ou estado incerto | Idempotência, constraints, conciliação, nenhuma repetição automática insegura. |
| Fraude ou código adulterado | Conferir credor/valor no canal autorizado, registrar origem e não inferir autenticidade. |
| Vazamento de documentos ou tokens | Isolamento, criptografia, logs redigidos, acesso mínimo e testes de autorização. |
| Escopo excessivo | Entregar MVP primeiro e evoluir por fase com critérios de aceite. |
| Restrições de Google/serviços financeiros | OAuth oficial, aprovação aplicável, contratação e homologação antes de produção. |
| Perda de arquivos em reimplantação | Armazenamento privado durável, backups e teste de restauração. |

Pendências a decidir com Felipe antes de produção real:
1. Nome comercial e identidade visual finais.
2. Fornecedores reais de água, luz, internet, forma de cobrança do aluguel e banco utilizado (não solicitar senhas ou códigos de autenticação).
3. E-mail de recebimento, modalidade de integração e autorização.
4. Compra/contratação de infraestrutura e provedor autorizado; orçamento.
5. Política de retenção e responsáveis por privacidade/suporte.
6. Necessidade de contas compartilhadas com moradores e pagamento parcial.
7. Validação de requisitos regulatórios, comerciais e técnicos da fase financeira.

## 17. Referências de viabilidade e segurança

Referências consultadas/indicadas para validar integrações, sem substituir documentação vigente, condições contratuais nem revisão jurídica:

- Banco Central do Brasil. Funções das instituições participantes do Open Finance: https://bcb.gov.br/meubc/faqs/p/funcoes-das-instituicoes-participantes-do-open-finance
- Banco Central do Brasil. Pix Automático: https://www.bcb.gov.br/meubc/faqs/p/pix-automatico
- Banco Central do Brasil. Negócio Open Finance: https://www.bcb.gov.br/estabilidadefinanceira/negocio-open-finance
- Banco do Brasil. DDA — Débito Direto Autorizado e distinção de contas de concessionárias: https://www.bb.com.br/site/pra-voce/contas/todos-os-produtos-e-servicos/debito-direto-autorizado/
- ANPD. Guia orientativo de segurança da informação para agentes de tratamento de pequeno porte: https://www.gov.br/anpd/pt-br/centrais-de-conteudo/materiais-educativos-e-publicacoes/processo-guia-orientativo-sobre-seguranca-da-informacao-para-agentes-de-tratamento-de-pequeno-porte.pdf

---

## 18. Instruções de implementação para o agente Claude

Você atuará como engenheiro de software sênior full-stack. Use este documento como ERS do projeto CentralPay. O objetivo agora é construir a Fase 1 funcional, não somente escrever um plano, uma landing page ou gerar maquetes.

### 18.1 Ordem de execução

1. Leia a ERS e inspecione o diretório/repositório existente, as ferramentas disponíveis e instruções locais. Não sobrescreva trabalho existente sem necessidade.
2. Produza plano curto de implementação, backlog por IDs RF e arquitetura. Declare premissas e riscos. Registre divergências como ADRs.
3. Inicialize o projeto com stack compatível, Docker Compose, SCM, .env.example e CI. Configure PostgreSQL, migrations e Identity.
4. Implemente autenticação, autorização por usuário, residências, categorias e fornecedores. Inclua seeds fictícios opt-in.
5. Implemente faturas, regras de estado, recorrência, importação/anexos manuais e histórico. Teste invariantes e isolamento.
6. Implemente dashboard, calendário, notificações, relatórios, registro manual de quitação/correção e UI responsiva.
7. Execute testes, lint, build e migrations; teste fluxo E2E e revise interface em desktop/mobile. Corrija falhas encontradas.
8. Atualize README e documentação. Entregue resumo objetivo do implementado, requisitos não atendidos, comandos de execução e resultados verificados.

### 18.2 Restrições para a geração do código

- Não implementar movimentação de dinheiro real nem inventar APIs, tokens de acesso, contratos ou integrações.
- Não solicitar senhas bancárias, CPF desnecessário ou dados pessoais reais. Não incluir códigos de pagamento utilizáveis no seed.
- Não realizar deploy em uma conta real, contratação de serviço pago, autorização OAuth ou ação externa irreversível sem aprovação explícita.
- Não usar mocks em produção ou declarar que uma integração existe quando o adapter é simulado. Mock deve ser identificável e segregado.
- Não substituir o backend ou PostgreSQL por armazenamento apenas no navegador.
- Não deixar endpoints, botões ou formulários essenciais sem implementação. Se houver bloqueio externo, documente e implemente alternativa local segura.
- Não afirmar que testes foram executados se não foram. Informe o comando, resultado e limitações.
- Utilizar bibliotecas oficiais/estáveis quando possível. Verificar documentação atual antes de integrar APIs ou fixar versões.
- Se precisar dividir a execução em etapas devido a limites de contexto, manter checkpoint em docs/traceability.md com RF concluídos, testes e próximos passos.
- Ao encontrar conflito de requisitos, priorize integridade, privacidade, segurança e escopo da fase 1; registre a decisão e peça confirmação apenas se bloquear o progresso.

### 18.3 Matriz de rastreabilidade esperada

Crie docs/traceability.md com uma linha por requisito RF, RN e RNF:
 
| ID | Fase | Componente | Arquivo/endpoint | Teste | Status | Evidência/observação |
|---|---|---|---|---|---|---|
| RF-014 | 1 | Faturas | A preencher | CT-03 | Pendente | Implementar |
| RF-046 | 1 | Quitação | A preencher | CT-14/15 | Pendente | Manual, sem transação bancária |
| RF-053 | 4 | Pagamento | Não implementado | CT-24 | Futuro | Depende de parceiro homologado |

Estados permitidos: Pendente, Em desenvolvimento, Implementado, Testado, Bloqueado e Futuro. Não rotular “Testado” sem evidência.

### 18.4 Prompt de início (copiar junto ao arquivo)

> Leia integralmente a ERS_CentralPay_v1.0.md. Implemente o projeto CentralPay começando pela Fase 1/MVP, usando a stack proposta e requisitos numerados. Faça a aplicação funcionar de ponta a ponta, do login ao cadastro/importação de conta, dashboard e registro manual de pagamento, com backend C#, PostgreSQL e frontend responsivo. Utilize dados fictícios, testes automatizados, migrations e ambiente Docker local. Implemente as tarefas em ordem, registre a rastreabilidade e execute os testes que estiverem disponíveis, corrigindo falhas. Não realize pagamentos reais, não invente integrações e não faça deploy externo nem use serviços pagos sem minha aprovação. Só avance para as fases futuras após conclusão verificável do MVP e minha autorização. Ao final, mostre o que foi implementado, o que falta, as decisões tomadas e como executar o projeto localmente.
