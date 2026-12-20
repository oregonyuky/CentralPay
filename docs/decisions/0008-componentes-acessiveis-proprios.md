# ADR-0008 — Componentes acessíveis próprios

**Contexto.** A ERS 9.1 sugere “biblioteca de componentes acessíveis”.

**Decisão.** O MVP usa elementos nativos com semântica correta (label/`aria-describedby`/`aria-invalid` em campos, `<dialog>` modal nativo com foco preso e Esc, `role="tablist"`, toasts `aria-live`, badges de situação sempre textuais, foco visível global) em vez de adicionar uma biblioteca. Menos dependências e superfície; o conjunto necessário é pequeno.

**Consequências.** Se a interface crescer (menus complexos, combobox com busca), adotar Radix UI ou React Aria. Auditoria WCAG 2.2 AA com ferramenta automática + revisão manual ainda pendente (CT-26).
