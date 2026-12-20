# ADR-0010 — Importação manual cria rascunho

**Decisão.** O upload em `/imports` cria o registro de importação (status REVISAO), o documento privado e uma fatura RASCUNHO vinculada (CT-12: “upload cria rascunho, não altera total”). A confirmação preenche e confirma o rascunho **ou**, se o titular associar uma previsão (RN-15), preenche e confirma a previsão, move o documento para ela e remove o rascunho (que nunca teve efeito financeiro). Documento repetido (mesmo SHA-256 do mesmo titular) é recusado com o registro existente. Descartar remove rascunho e arquivo. Extração automática é fase 2.
