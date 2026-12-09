# Implementation Plan: Preços na página principal, cadastro com confirmação de e-mail e wizard do primeiro agente

**Branch**: `036-landing-pricing-signup-wizard` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/036-landing-pricing-signup-wizard/spec.md`

## Summary

A feature tem três frentes:

1. **Página principal** (US1). O `ux-designer` redesenha a página para ter no máximo metade da rolagem
   atual:
   - WhatsApp e Telegram ficam numa só seção com alternância;
   - recursos e personalização ficam compactos;
   - entra a seção "Preços", que lê o catálogo público `GET /plans`, o mesmo do painel.

   O botão de cada plano leva a `/register` e guarda o plano escolhido no navegador (R6).
2. **Confirmação do e-mail no cadastro** (US2):
   - O cadastro cria a conta com o e-mail não confirmado (`email_verified_at` nulo) e envia um código de
     6 dígitos, guardado só como hash (R1, R2).
   - O painel e a API do painel exigem o e-mail confirmado por um requisito na policy padrão do
     `[Authorize]`. O requisito consulta o usuário com cache curto, sem claim nova no JWT (R3).
   - Os endpoints de confirmar, reenviar e trocar o e-mail usam uma policy que aceita conta pendente.
   - As contas que já existem são marcadas como confirmadas na migração (R4).
3. **Wizard "Crie seu agente"** (US3). Abre na página `/admin/comecar`, fora do layout do painel, quando
   a conta não tem nenhum agente (R5):
   - **Dados básicos**: cria o agente no Gratuito pelo `POST /agents` existente.
   - **Selecionar plano**: usa o catálogo.
   - **Pagamento**: usa o checkout existente (`/admin/plan/checkout`) com a nova origem
     `primeiro-agente`. Essa origem mostra o cabeçalho de 3 etapas do wizard e termina no painel do
     agente (R7).

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend).

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, `IMemoryCache`, `RandomNumberGenerator`
  e SHA-256 (BCL), e os e-mails transacionais da feature 025 (fila e MailerSend, com o modelo embutido
  `email-verification`).
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. A migração `AddEmailVerification`:
- cria a coluna `email_verified_at` em `avabot_users`, preenchida com `created_at` para as contas que já
  existem;
- cria a tabela `avabot_email_verification_codes`.

**Testing**:
- xUnit + Moq:
  - geração e validação do código: validade, 5 tentativas, uso único;
  - limites de reenvio: 60 s e 5 por hora;
  - troca de e-mail;
  - requisito de e-mail confirmado: conta pendente recebe 403, contas antigas passam;
  - cadastro sem o e-mail de boas-vindas, que passa a ser enviado só na confirmação.
- `AvaBot.Tests.API`: cadastro → painel bloqueado → confirmar → painel liberado. Só compila no ambiente
  local.
- Frontend: tsc, lint e build. Altura da página principal medida no navegador a 1366 e 390 px.

**Target Platform**: o cluster Kubernetes atual, em Homolog e Produção. Nada novo na infraestrutura.

**Project Type**: webapp (backend + frontend).

**Performance Goals**:
- O requisito de e-mail confirmado não pode acrescentar consulta por requisição: o resultado fica em
  cache de 60 s por usuário, e só os confirmados entram no cache.
- A página principal carrega o catálogo numa chamada só.

**Constraints**:
- O código nunca vai em claro para o banco nem para os logs.
- O JWT não muda: as claims continuam `sub`, `email` e `name`.
- O checkout e as regras de cobrança das features 032 a 035 não mudam.

**Scale/Scope**:
- Backend: 1 tabela, 1 coluna, 3 endpoints e 1 modelo de e-mail.
- Frontend: página principal redesenhada, tela "Confirme seu e-mail", página do wizard e uma origem nova
  no checkout.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| I. Skills obrigatórias: `dotnet-architecture` (entidade, repositório e migração), `dotnet-auth` (referência para a mudança na autenticação) e `react-architecture` (service e store) | ✅ previstas nas tarefas |
| II. Secrets e logs: o código só como hash SHA-256, nunca em log nem na resposta | ✅ R2 |
| II. Commits `fix:`, só quando pedido | ✅ |
| IV. Agentes: `ux-designer` (página principal, wizard e tela de confirmação), `dotnet-developer`, `frontend-react-developer`, `qa-developer` (testes), `analyst` (docs) | ✅ |
| V. Autenticação: JWT próprio, sem esquema novo de login, claims sem mudança, `[Authorize]` na classe | ✅ R3. A confirmação do e-mail é um requisito de autorização, não um login novo |
| V. Tabela de endpoints de autenticação | ⚠ entram `POST auth/email-verification/confirm`, `POST auth/email-verification/resend` e `PUT auth/email-verification/email`, que não emitem login novo. Precisa de emenda PATCH na constitution (via `/speckit.constitution`), como na recuperação de senha. Fica como follow-up e não bloqueia |
| V. Tabelas snake_case com prefixo `avabot_` | ✅ |
| VI. Frontend: estado em Zustand, avisos com sonner, Tailwind | ✅ |
| VII. Deploy: nada novo; a migração roda no deploy como hoje | ✅ |

**Resultado**: passa. Há um follow-up documental: a emenda PATCH que lista os 3 endpoints.

**Re-check pós-design**: os contratos (`contracts/api.md`) e o modelo de dados mantêm as claims, as rotas
de login e o isolamento por membros. Continua passando.

## Project Structure

### Documentation (this feature)

```text
specs/036-landing-pricing-signup-wizard/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
├── design/            # ux-designer (fase de implementação)
└── tasks.md           # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── AvaBot.Domain/Models/User.cs                          # + EmailVerifiedAt, IsEmailVerified
├── AvaBot.Domain/Models/EmailVerificationCode.cs         # novo
├── AvaBot.DTO/Auth/                                      # EmailVerificationConfirmInfo, ChangeEmailInfo; UserInfo.EmailVerified
├── AvaBot.Infra.Interfaces/Repository/IEmailVerificationCodeRepository.cs
├── AvaBot.Infra/Repository/EmailVerificationCodeRepository.cs
├── AvaBot.Infra/Context/AvaBotContext.cs                 # mapeamento + migração AddEmailVerification
├── AvaBot.Application/Services/EmailVerificationService.cs   # gerar, enviar, confirmar, reenviar, trocar e-mail
├── AvaBot.Application/Services/UserService.cs            # cadastro sem boas-vindas; boas-vindas na confirmação
├── AvaBot.Application/EmailTemplates/email-verification/ # subject.txt, body.html, body.txt
├── AvaBot.API/Auth/EmailVerifiedRequirement.cs           # requisito + handler (cache 60 s)
├── AvaBot.API/Program.cs                                 # DefaultPolicy com o requisito; policy "PendingEmail"
├── AvaBot.API/Controllers/AuthController.cs              # 3 endpoints; login/me liberados para pendentes
├── AvaBot.Tests/…                                        # qa-developer
└── AvaBot.Tests.API/…                                    # qa-developer

frontend/src/
├── pages/LandingPage.tsx                                 # reorganizada (design do ux-designer)
├── components/landing/ChannelsShowcase.tsx               # WhatsApp/Telegram em alternância (reaproveita os demos)
├── components/landing/PricingSection.tsx                 # catálogo público
├── components/plans/PlanCards.tsx                        # cartões compartilhados entre a página principal e o wizard
├── lib/signupPlan.ts                                     # plano lembrado (localStorage)
├── pages/auth/RegisterPage.tsx                           # etapa 1 de 2
├── pages/auth/VerifyEmailPage.tsx                        # /confirmar-email (etapa 2 de 2)
├── components/common/ProtectedRoute.tsx                  # pendente → /confirmar-email
├── pages/admin/FirstAgentWizardPage.tsx                  # /admin/comecar
├── components/admin/layout/AdminLayout.tsx               # sem agentes → /admin/comecar
├── components/admin/payments/checkout/checkoutParams.ts  # origem "primeiro-agente"
└── pages/admin/CheckoutPage.tsx                          # cabeçalho do wizard na origem nova
```

**Structure Decision**: segue a estrutura atual (`backend/` e `frontend/`). Nenhum projeto novo.

## Complexity Tracking

Nenhuma violação. A emenda PATCH da constitution (os 3 endpoints) fica como follow-up documental.
