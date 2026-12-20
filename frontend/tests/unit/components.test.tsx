import { render, screen } from "@testing-library/react";
import { StateBadge } from "@/components/ui";

describe("StateBadge", () => {
  it("exibe situação textual além da cor (RNF-10)", () => {
    render(<StateBadge state="ABERTA" dueStatus="ATRASADA" />);
    expect(screen.getByText(/Aberta · Atrasada/)).toBeInTheDocument();
  });

  it("rotula quitação manual como pagamento informado, nunca como confirmado pelo banco", () => {
    render(<StateBadge state="QUITADA_INFORMADA" />);
    expect(screen.getByText("Pagamento informado")).toBeInTheDocument();
    expect(screen.queryByText(/banco/i)).not.toBeInTheDocument();
  });
});
