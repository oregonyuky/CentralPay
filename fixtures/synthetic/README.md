# Fixtures sintéticas

Somente dados fictícios (ERS 2.4, 18.2). Códigos de pagamento de teste são gerados em tempo de execução por
`backend/tests/CentralPay.TestSupport/SyntheticCodes.cs` (banco 999, recebedor “RECEBEDOR FICTICIO”, chave Pix nula
`00000000-0000-4000-8000-000000000000`) e **nunca** fazem parte de seeds ou ambientes públicos. O seed de demonstração
(`seed-demo`) reproduz o cenário 7.3 sem códigos de pagamento.

| Arquivo/gerador | Uso |
|---|---|
| `SyntheticCodes.BankLine` | Linha digitável de boleto (47 dígitos) estruturalmente válida |
| `SyntheticCodes.UtilityLine` | Linha de arrecadação (48 dígitos), módulos 10 e 11 |
| `SyntheticCodes.Pix` | Pix copia e cola com CRC16 válido |
| PDFs mínimos nos testes | `%PDF-1.4 … %%EOF` gerados em memória |
