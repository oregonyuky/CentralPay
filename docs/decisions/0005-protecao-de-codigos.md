# ADR-0005 — Proteção de códigos de pagamento

**Decisão.** Linha digitável e Pix copia e cola são criptografados por conversor do EF com ASP.NET Data Protection (chaves em diretório fora do banco, compartilhado por API e worker). A API nunca devolve o código em claro em listas, detalhes, exportações ou eventos; `POST /invoices/{id}/payment-code/reveal` devolve o código apenas para fatura ABERTA e código estruturalmente válido, e registra `CODIGO_COPIADO` (sem o conteúdo). A UI exige confirmação mostrando valor e fornecedor esperados.

**Consequências.** Não há busca SQL por código; a deduplicação exata compara em memória os candidatos do mesmo fornecedor. Backup das chaves é obrigatório.
