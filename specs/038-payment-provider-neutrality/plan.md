# Implementation Plan: Pagamentos sem expor o provedor (regras da skill pagamento-asaas)

**Branch**: `038-payment-provider-neutrality` | **Date**: 2026-12-10 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/038-payment-provider-neutrality/spec.md`

## Summary

Alinhar o AvaBot à skill `pagamento-asaas` nas 7 diferenças da spec (D1–D7), sem mudar regra de
cobrança:

- **Textos e código do frontend** neutros ("instituição de pagamento parceira"), com o script
  `check-provider-neutrality.mjs` no `npm run lint`.
- **PDF do boleto pela API**: rota nova `GET purchases/{id}/boleto`, que relê a cobrança, baixa o PDF
  do provedor (só `https://*.asaas.com`, ≤ 5 MB, `%PDF`) e o devolve; `bankSlipUrl` sai da resposta e
  entra `pdfAvailable`. O frontend baixa como `Blob` com o JWT.
- **Webhook** em `/api/webhooks/payments` (controller `PaymentWebhookController`); rota antiga removida.
- **Banco e Domain** com nomes `gateway_*` / `Gateway*Id`: migração `NeutralPaymentGatewayNames` só com
  `RenameColumn` e `RenameIndex`.
- **Secrets** `AVABOT_PAYMENT_*` e `AVABOT_HOMOLOG_PAYMENT_*`; pipelines falham se só houver os nomes
  antigos.
- **Testes de neutralidade** no backend (`ProviderNeutralityTest`).
- **Docs**: `docs/PAYMENTS.md` e `deploy/k8s/README.md` com rota, secrets e recadastro do webhook.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend); YAML + Bash (GitHub Actions); Node (script `.mjs` do lint)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, `IHttpClientFactory` (cliente `Asaas` existente, da skill `dotnet-asaas`), FluentValidation; frontend com Fetch API, sonner. **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Migração `NeutralPaymentGatewayNames`: renomeia 6 colunas e 2 índices, sem tabela nem coluna nova e sem cópia de dados.
**Testing**: xUnit + Moq + FluentAssertions (`AvaBot.Tests`); `npm run lint` com o script de neutralidade; roteiro manual no Sandbox (quickstart).
**Target Platform**: API Linux no Kubernetes (`avabot`, `avabot-homolog`); SPA no navegador.
**Project Type**: webapp (backend + frontend).
**Performance Goals**: download do boleto em até 5 s no p95 (um `GET payments/{id}` + o download do PDF, ≤ 5 MB).
**Constraints**: nenhuma requisição do navegador ao domínio do provedor; nenhuma resposta com nome, ids ou URL do provedor; valores e regras de cobrança inalterados; migração sem perda.
**Scale/Scope**: ~40 arquivos do backend com a renomeação das propriedades (mecânica), 1 rota nova, 1 controller renomeado, 1 migração, ~7 arquivos do frontend, 2 workflows, 2 docs.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Verificação | Status |
|---|---|---|
| I. Skills obrigatórias | migração e propriedades pelo padrão `dotnet-architecture`; adaptador segue `dotnet-asaas`; frontend pelo padrão `react-architecture` (service + types) | ✅ |
| II. Secrets | nenhum valor no Git; renomeação feita pelo dono no GitHub; pipelines citam nomes, nunca valores | ✅ |
| II. Commits / docs | `fix:`; docs pelo `analyst` em `docs/` | ✅ |
| III. Estrutura | backend em `backend/`, script em `frontend/scripts/`, workflows em `.github/workflows/` | ✅ |
| IV. Responsabilidades | `dotnet-developer` (backend e migração), `frontend-react-developer` (textos, boleto, script), `qa-developer` (testes), `devops-engineer` (pipelines, `deploy/k8s/README.md`), `analyst` (`docs/PAYMENTS.md`) | ✅ |
| V. Banco | colunas `snake_case`, índices renomeados, sem cascade novo | ✅ |
| V. Segurança | rota do boleto com `[Authorize]` e filtro por membro; lista de hosts permitidos contra SSRF; sem log da URL; webhook mantém o token em tempo constante | ✅ |
| V. Contratos camelCase | `pdfAvailable` igual no DTO e no type TS | ✅ |
| VI. Frontend | sem dependência nova (sem Vitest); Fetch API; sonner nos erros; `npm run lint` passa | ✅ |
| VII. Deploy | homologação primeiro, sob demanda; alteração de secrets e do webhook só com confirmação do usuário | ✅ |

A constitution cita `PowerBI:SecretEncryptionKey` e `POWERBI_SECRET_ENCRYPTION_KEY`: não mudam (spec,
Assumptions). Sem violações; Complexity Tracking vazio.

**Pós-design**: o design (research R1–R7, data-model, contratos) mantém todos os itens acima. Sem
violações novas.

## Project Structure

### Documentation (this feature)

```text
specs/038-payment-provider-neutrality/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── AvaBot.Domain/Models/            User, UserSavedCard, AgentPurchase, AgentSubscription, PaymentEvent (Asaas*Id → Gateway*Id)
├── AvaBot.DTO/PaymentDTOs.cs        BoletoDisplayInfo: bankSlipUrl → pdfAvailable
├── AvaBot.Infra.Interfaces/AppServices/IAsaasAppService.cs   + DownloadBankSlipAsync
├── AvaBot.Infra/AppServices/AsaasAppService.cs              + download com hosts permitidos, 5 MB, %PDF
├── AvaBot.Infra/Context/AvaBotContext.cs                     nomes de coluna e índice gateway_*
├── AvaBot.Infra/Migrations/*_NeutralPaymentGatewayNames.cs   RenameColumn/RenameIndex
├── AvaBot.Infra/Repository/*.cs                              propriedades renomeadas
├── AvaBot.Application/Services/Payments/*.cs                 propriedades renomeadas; PaymentCheckoutFactory com pdfAvailable; BoletoDownloadService (novo)
├── AvaBot.API/Controllers/PaymentWebhookController.cs        (renomeado de AsaasWebhookController; rota webhooks/payments)
├── AvaBot.API/Controllers/PaymentController.cs               + GET purchases/{id}/boleto
└── AvaBot.Tests/
    ├── API/Controllers/PaymentWebhookControllerTest.cs       (renomeado)
    ├── Application/Services/Payments/BoletoDownloadServiceTest.cs
    ├── Infra/AppServices/AsaasAppServiceTest.cs              + download (host, tamanho, %PDF)
    └── Payments/ProviderNeutralityTest.cs
frontend/
├── scripts/check-provider-neutrality.mjs
├── package.json                                              lint: eslint . && node scripts/check-provider-neutrality.mjs
└── src/
    ├── Services/PaymentService.ts                            + downloadBoleto (Blob)
    ├── types/payment.ts                                      pdfAvailable
    └── components/admin/payments/{BoletoPanel,CreditCardForm,checkout/OrderSummary}.tsx, components/admin/plans/PurchaseHistoryTable.tsx
.github/workflows/deploy-prod.yml, deploy-homolog.yml        secrets AVABOT_*PAYMENT_*; aviso de nome antigo
deploy/k8s/README.md                                         tabela de secrets e URL do webhook
docs/PAYMENTS.md                                             rota, secrets, boleto, colunas gateway_*
```

**Structure Decision**: webapp existente (`backend/` + `frontend/`), sem projeto novo. O download do
boleto fica num serviço de Application (`BoletoDownloadService`), que confere membro, forma e cobrança
e chama o adaptador; o controller só traduz para `File(...)` ou o envelope de erro.

## Ordem de execução

1. `dotnet-developer`: renomeação das propriedades + `AvaBotContext` + migração (editada para
   `RenameIndex`) → build e testes existentes verdes.
2. `dotnet-developer`: `DownloadBankSlipAsync`, `BoletoDownloadService`, rota, `pdfAvailable`,
   controller do webhook renomeado.
3. `qa-developer`: testes novos e renomeados (`ProviderNeutralityTest`, download, webhook).
4. `frontend-react-developer`: textos, comentários, tipo, `downloadBoleto`, `BoletoPanel`, script e
   `lint`.
5. `devops-engineer`: pipelines e `deploy/k8s/README.md`.
6. `analyst`: `docs/PAYMENTS.md`.
7. Publicação em homologação com os secrets novos e o webhook recadastrado (confirmação do usuário),
   roteiro do quickstart; depois produção.

## Complexity Tracking

Sem violações da constitution.
