import { render, screen } from "@testing-library/react";
import { ExtractionPanel, formatExtractedValue } from "@/features/imports/extraction";
import type { ExtractionSnapshot } from "@/lib/types";

const done: ExtractionSnapshot = {
  status: "CONCLUIDA",
  usedOcr: false,
  completedAt: "2026-12-20T12:00:00Z",
  fields: [
    { name: "amount", value: "187.43", source: "CODIGO", confidence: "ALTA", page: 1 },
    { name: "dueDate", value: "2026-12-23", source: "TEXTO", confidence: "MEDIA", page: 1 },
    { name: "paymentLine", value: "83650••••••1234", source: "TEXTO", confidence: "MEDIA", page: 2 },
  ],
};

describe("ExtractionPanel", () => {
  it("mostra cada sugestão com origem e confiança, sem prometer confirmação automática", () => {
    render(<ExtractionPanel extraction={done} />);
    expect(screen.getByText("Valor")).toBeInTheDocument();
    expect(screen.getByText("confiança alta")).toBeInTheDocument();
    expect(screen.getAllByText("conferir")).toHaveLength(2);
    expect(screen.getByText(/código de pagamento · pág\. 1/)).toBeInTheDocument();
    expect(screen.getByText("83650••••••1234")).toBeInTheDocument();
  });

  it("explica o motivo quando a leitura falha (RF-035)", () => {
    render(<ExtractionPanel extraction={{ status: "PROTEGIDO", usedOcr: false, fields: [], completedAt: "2026-12-20T12:00:00Z" }} onRetry={() => {}} />);
    expect(screen.getByText(/protegido por senha/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Ler o documento de novo/ })).toBeInTheDocument();
  });

  it("avisa que está lendo enquanto pendente", () => {
    render(<ExtractionPanel extraction={{ status: "PENDENTE", usedOcr: false, fields: [], completedAt: null }} />);
    expect(screen.getByText("Lendo o documento…")).toBeInTheDocument();
  });

  it("não mostra nada em importações sem leitura", () => {
    const { container } = render(<ExtractionPanel extraction={null} />);
    expect(container).toBeEmptyDOMElement();
  });
});

describe("formatExtractedValue", () => {
  it("formata data, valor e competência no padrão brasileiro", () => {
    expect(formatExtractedValue({ name: "dueDate", value: "2026-12-23", source: "TEXTO", confidence: "MEDIA", page: null })).toBe("23/12/2026");
    expect(formatExtractedValue({ name: "amount", value: "187.43", source: "TEXTO", confidence: "MEDIA", page: null })).toMatch(/R\$\s?187,43/);
  });
});
