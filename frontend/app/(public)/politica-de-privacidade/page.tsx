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
      <h2 className="mt-4 font-semibold">Pagamentos</h2>
      <p>A CentralPay não realiza pagamentos nem custodia recursos. Registros de pagamento são declarações suas (&ldquo;Pagamento informado&rdquo;), não confirmações bancárias.</p>
    </article>
  );
}
