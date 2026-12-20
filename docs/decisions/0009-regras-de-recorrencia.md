# ADR-0009 — Regras de recorrência

**Decisões (premissas a confirmar com o responsável).**
- O vencimento gerado fica **no mês da própria competência** (dia nominal ou último dia do mês), coerente com CT-08 (competência 02/2027 → 28/02/2027). Contas que vencem no mês seguinte à competência podem ser ajustadas na revisão da previsão.
- Previsões são geradas quando a competência chega (data local do titular), não antecipadamente. Ao criar ou retomar um modelo, a competência corrente é gerada imediatamente.
- Ao retomar um modelo pausado, competências do período de pausa **não** são geradas retroativamente.
- Valor FIXO gera previsão com valor (confirmação manual); VARIÁVEL gera previsão sem valor, fora dos totais até revisão.
