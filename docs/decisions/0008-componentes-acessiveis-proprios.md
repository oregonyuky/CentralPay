# ADR-0008 — Componentes acessíveis próprios

**Contexto.** A ERS 9.1 sugere “biblioteca de componentes acessíveis”.

**Decisão.** O MVP usa elementos nativos com semântica correta (label/`aria-describedby`/`aria-invalid` em campos, `<dialog>` modal nativo com foco preso e Esc, `role="tablist"`, toasts `aria-live`, badges de situação sempre textuais, foco visível global) em vez de adicionar uma biblioteca. Menos dependências e superfície; o conjunto necessário é pequeno.

**Consequências.** Se a interface crescer (menus complexos, combobox com busca), adotar Radix UI ou React Aria. Auditoria automática (axe, WCAG 2.x A/AA) feita em 20/12/2026 e mantida no E2E (`responsive-a11y.spec.ts`); a revisão manual com leitor de tela e zoom de 200% ainda está pendente (CT-26).
