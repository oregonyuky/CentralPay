import type { Metadata } from "next";

export const metadata: Metadata = { title: "Política de privacidade" };

/** Texto-base (RNF-08). Deve ser validado juridicamente antes de operação com dados reais. */
export default function PrivacyPolicyPage() {
  return (
    <article className="prose max-w-2xl rounded-xl border border-line bg-white p-6 text-sm leading-relaxed">
      <h1 className="mb-2 text-2xl font-semibold">Política de privacidade (versão 2026-12, rascunho)</h1>
      <p className="mb-4 rounded bg-warn-50 p-3 text-warn">
        Documento provisório para ambiente de desenvolvimento e validação. Bases legais, controlador, encarregado e prazos de retenção precisam de
        validação jurídica antes de uso com dados reais.
      </p>
      <h2 className="mt-4 font-semibold">Quais dados tratamos</h2>
      <p>Nome, e-mail, senha (armazenada somente como hash), fuso horário e os dados que você cadastra: residências, fornecedores, categorias, faturas, documentos anexados, registros de pagamento informados e preferências de notificação. Não solicitamos CPF, endereço completo, senhas bancárias ou de concessionárias.</p>
      <h2 className="mt-4 font-semibold">Para que usamos</h2>
      <p>Exclusivamente para organizar suas contas, calcular totais, gerar lembretes e manter o histórico que você consulta. Não vendemos nem compartilhamos dados com terceiros para publicidade.</p>
      <h2 className="mt-4 font-semibold">Segurança</h2>
      <p>Isolamento de dados por titular, códigos de pagamento criptografados e mascarados nas listagens, arquivos em armazenamento privado, logs sem dados sensíveis e sessões invalidadas no servidor ao sair.</p>
      <h2 className="mt-4 font-semibold">Retenção (proposta inicial)</h2>
      <p>Arquivos temporários por até 24 horas; logs operacionais sem dados sensíveis por 30 dias; exportações por 7 dias; demais dados enquanto a conta estiver ativa ou até solicitação de exclusão.</p>
      <h2 className="mt-4 font-semibold">Seus direitos</h2>
      <p>Em Configurações você pode exportar seus dados e excluir sua conta, com confirmação de senha. Canal de contato a definir pelo responsável antes da operação real.</p>
      <h2 className="mt-4 font-semibold">Integração com o Gmail (opcional)</h2>
      <p>
        Só é ativada se você conectar a sua conta, com o seu consentimento na tela do Google. O acesso é somente leitura (permissão
        &ldquo;gmail.messages.readonly&rdquo;): a CentralPay não envia, apaga nem altera e-mails. São buscadas apenas mensagens com anexo dos
        remetentes que você cadastrar. De cada mensagem aceita guardamos o anexo da fatura, o endereço do remetente, a data de recebimento e os
        identificadores da mensagem e do anexo (para não importar duas vezes). O texto dos e-mails não é guardado. O token de acesso fica
        criptografado e nunca aparece em telas, exportações ou logs. Ao desconectar ou excluir a conta, pedimos ao Google a revogação do acesso e
        apagamos o token. O uso das informações recebidas das APIs do Google segue a Política de Dados do Usuário dos Serviços de API do Google,
        incluindo os requisitos de uso limitado.
      </p>
      <h2 className="mt-4 font-semibold">DDA e APIs de fornecedores (opcional)</h2>
      <p>
        Quando houver um banco ou fornecedor contratado, você pode conectá-lo em Integrações, depois de ler o que ele traz e marcar o consentimento. A
        consulta é somente leitura: a CentralPay não paga, agenda nem altera cobranças. De cada fatura em aberto guardamos o nome do beneficiário,
        valor, vencimento, competência, número do documento, o código de pagamento (criptografado) e o PDF quando o provedor o envia, além do
        identificador da fatura no provedor (para não importar duas vezes). Tudo passa pela sua revisão. A credencial do provedor fica criptografada
        e nunca aparece em telas, exportações ou logs. Ao desconectar ou excluir a conta, pedimos ao provedor a revogação do acesso e apagamos a
        credencial. Nenhum banco ou fornecedor está contratado nesta versão.
      </p>
      <h2 className="mt-4 font-semibold">Open Finance pelo Pluggy (opcional, uso pessoal)</h2>
      <p>
        Só funciona se quem administra a instalação configurar o próprio acesso pessoal do Pluggy Passport, e só para a conta dessa pessoa. Seus
        dados bancários passam pela Pluggy, que os recebe dos bancos pelo Open Finance com a autorização que você dá no app do banco. A CentralPay
        lê as faturas dos cartões (beneficiário, valor, vencimento) e os boletos pagos no extrato, só para sugerir contas para revisão e avisar
        quando uma conta em aberto parece paga. Não guardamos o extrato: de cada fatura fica o que vai para a revisão, e de um pagamento encontrado
        fica só o aviso. As chaves ficam no servidor, fora do banco de dados, e nunca aparecem em telas, exportações ou logs. Para encerrar o acesso
        na Pluggy, revogue no Pluggy Passport ou no app do banco.
      </p>
      <h2 className="mt-4 font-semibold">Pagamentos</h2>
      <p>A CentralPay não realiza pagamentos nem custodia recursos. Registros de pagamento são declarações suas (&ldquo;Pagamento informado&rdquo;), não confirmações bancárias.</p>
    </article>
  );
}
