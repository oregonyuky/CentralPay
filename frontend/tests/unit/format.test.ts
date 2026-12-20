import { addMonths, currentMonth, formatDate, formatMoney, formatMonth, parseMoneyInput, sumMoney } from "@/lib/format";

describe("parseMoneyInput", () => {
  it.each([
    ["1.680,40", "1680.40"],
    ["1680,40", "1680.40"],
    ["1680.40", "1680.40"],
    ["300", "300.00"],
    ["R$ 110,4", "110.40"],
    ["1.000", "1000.00"],
    ["10.999", "10999.00"],
    ["0,99", "0.99"],
  ])("converte %s em %s", (input, expected) => {
    expect(parseMoneyInput(input)).toBe(expected);
  });

  it.each(["", "abc", "1,234,56", "1.2345", "1e3", "-5", "12,345"])("rejeita %s", (input) => {
    expect(parseMoneyInput(input)).toBeNull();
  });
});

describe("sumMoney", () => {
  it("soma em centavos sem erro de ponto flutuante (cenário 7.3)", () => {
    expect(sumMoney(["110.40", "300.00", "1000.00", "120.00", "150.00"])).toBe("1680.40");
    expect(sumMoney(["0.10", "0.20"])).toBe("0.30");
    expect(sumMoney([null, undefined])).toBe("0.00");
  });
});

describe("formatação pt-BR", () => {
  it("formata moeda", () => {
    expect(formatMoney("1680.40").replace(/\s/g, " ")).toBe("R$ 1.680,40");
    expect(formatMoney(null)).toBe("—");
  });

  it("formata data civil sem conversão de fuso", () => {
    expect(formatDate("2026-12-23")).toBe("23/12/2026");
    expect(formatDate(null)).toBe("—");
  });

  it("formata competência", () => {
    expect(formatMonth("2026-12")).toBe("dezembro de 2026");
  });

  it("navega entre meses com virada de ano", () => {
    expect(addMonths("2026-12", 1)).toBe("2027-01");
    expect(addMonths("2027-01", -1)).toBe("2026-12");
    expect(addMonths("2027-02", 12)).toBe("2028-02");
  });

  it("calcula o mês corrente no fuso de São Paulo", () => {
    // 01/01/2027 01:00 UTC ainda é 31/12/2026 em São Paulo (UTC-3).
    expect(currentMonth("America/Sao_Paulo", new Date("2027-01-01T01:00:00Z"))).toBe("2026-12");
  });
});
