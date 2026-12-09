# Tasks: Preços na página principal, cadastro com confirmação de e-mail e wizard do primeiro agente

**Input**: Design documents from `/specs/036-landing-pricing-signup-wizard/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: os testes unitários e de API ficam com o `qa-developer`, como manda a constitution.

## Format: `[ID] [P?] [Story] Description`

## Phase 1: Setup (design)

- [X] T001 O `ux-designer` produz o design em `specs/036-landing-pricing-signup-wizard/design/`, seguindo `contracts/ui.md`:
  - **Arquivos**:
    - `landing/` (HTML e CSS da página principal reduzida);
    - `pricing/` (os cartões `PlanCards`, compartilhados entre a página principal e o wizard);
    - `verify-email/` (a tela de confirmação, com o campo de 6 caixas);
    - `first-agent-wizard/` (o layout em foco e as 3 etapas);
    - `README.md`.
  - **Medição**: o `README.md` registra a altura atual da página principal (`scrollHeight` a 1366×768 e a 390×844), que é a referência do SC-001.

---

## Phase 2: Foundational (backend da confirmação)

**Purpose**: o modelo, a migração e o requisito de autorização de que US2 e US3 dependem.

- [X] T002 Em `backend/AvaBot.Domain/Models/User.cs`:
  - adicionar `EmailVerifiedAt` (`DateTime?`) e `IsEmailVerified`;
  - criar `backend/AvaBot.Domain/Models/EmailVerificationCode.cs` com os campos de `data-model.md`.
  - Usar a skill `dotnet-architecture`.
- [X] T003 Em `backend/AvaBot.Infra/Context/AvaBotContext.cs`, mapear `email_verified_at` e a tabela `avabot_email_verification_codes`, com FK em cascade e o índice `(user_id, created_at desc)`.
- [X] T004 Criar a migração `AddEmailVerification` em `backend/AvaBot.Infra/Migrations/`. O `update avabot_users set email_verified_at = created_at` vale para as contas que já existem. Atualizar também `backend/avabot.sql`, se o projeto mantém esse arquivo.
- [X] T005 [P] Criar o repositório:
  - **Interface**: `backend/AvaBot.Infra.Interfaces/Repository/IEmailVerificationCodeRepository.cs`.
  - **Implementação**: `backend/AvaBot.Infra/Repository/EmailVerificationCodeRepository.cs`.
  - **Métodos**: `CreateAsync`, `GetCurrentAsync(userId, now)`, `GetLastAsync(userId)`, `CountSinceAsync(userId, since)`, `InvalidateOpenAsync(userId, now)` e `UpdateAsync`.
  - **Registro**: no DI do Application.
- [X] T006 [P] Em `backend/AvaBot.DTO/Auth/`:
  - adicionar `UserInfo.EmailVerified`;
  - criar `EmailVerificationConfirmInfo { Code }`, `EmailVerificationChangeEmailInfo { Email }`, `EmailVerificationStatusInfo { Email, EmailVerified, ResendAvailableAt, ExpiresAt }` e `EmailVerificationFailureInfo { AttemptsLeft, RequiresNewCode }`;
  - ajustar o mapeamento do AutoMapper.
- [X] T007 Criar `backend/AvaBot.API/Auth/EmailVerifiedRequirement.cs` (requisito e handler):
  - lê `User.GetUserId()`;
  - consulta `IsEmailVerified`;
  - guarda só o resultado positivo, por 60 s, no `IMemoryCache` (chave `email-verified:{userId}`).
- [X] T008 Em `backend/AvaBot.API/Program.cs`:
  - pôr o `EmailVerifiedRequirement` na `DefaultPolicy` (JwtBearer + usuário autenticado + requisito);
  - criar a policy `PendingEmail` (só JwtBearer + usuário autenticado);
  - registrar um `IAuthorizationMiddlewareResultHandler` que transforma a falha do requisito em 403 com `{ sucesso:false, mensagem:"Confirme seu e-mail para continuar.", codigo:"email_not_verified" }`;
  - manter a policy do MCP sem mudança.

**Checkpoint**: o build compila, a migração é gerada e as contas que já existem continuam acessando o painel.

---

## Phase 3: User Story 1 - Página principal mais curta e com preços (Priority: P1) 🎯 MVP

**Goal**: página principal com no máximo metade da rolagem atual e com a seção de preços ligada ao catálogo.

**Independent Test**: os passos da seção 1 do quickstart.

- [X] T009 [P] [US1] Criar `frontend/src/lib/signupPlan.ts`, que lê, grava e limpa `avabot.signupPlan` (`{ planKey, billingCycle, savedAt }`) e expira em 7 dias.
- [X] T010 [P] [US1] Criar `frontend/src/components/plans/PlanCards.tsx` seguindo `design/pricing`:
  - **Entradas**: catálogo, ciclo, plano selecionado, rótulo e ação do botão por plano.
  - **Formatação**: reaproveitar `planFormat.ts`, inclusive o item "Personalizado" no Max.
  - **Alternância**: componente de mensal/anual com o percentual de desconto vindo do catálogo.
- [X] T011 [US1] Criar `frontend/src/components/landing/PricingSection.tsx` (`id="precos"`):
  - **Dados**: `GET /plans`, pelo service existente.
  - **Estados**: esqueleto durante o carregamento; no erro, "Não foi possível carregar os planos." com "Tentar de novo".
  - **Botões**: "Começar com {Plano}" e "Começar grátis".
  - **Navegação, conforme `contracts/ui.md`**: visitante → `/register?plano&ciclo`; logado sem agente → `/admin/comecar`; logado com agente → `/admin/plan`.
  - **Celular**: carrossel com snap.
- [X] T012 [P] [US1] Criar `frontend/src/components/landing/ChannelsShowcase.tsx`, com abas WhatsApp e Telegram que reaproveitam o conteúdo de `WhatsappDemo.tsx` e `TelegramDemo.tsx` num quadro compacto, seguindo `design/landing`.
- [X] T013 [US1] Reorganizar `frontend/src/pages/LandingPage.tsx` e compactar `FeaturesSection.tsx` e `AgentCustomization.tsx`, seguindo `design/landing`:
  - **Ordem das seções**: abertura de uma tela, canais, recursos, personalização, preços, CTA final;
  - **Menu do topo**: Recursos · Preços · Entrar · Criar conta;
  - **Âncora**: "Preços" rola até `#precos`.
- [X] T014 [US1] Medir no navegador a altura total da página a 1366×768 e a 390×844 e registrar em `specs/036-landing-pricing-signup-wizard/design/README.md`. A meta é ≤ 50% da altura medida no T001.

**Checkpoint**: a página principal fica mais curta, com preços iguais aos do painel, e os botões levam ao cadastro.

---

## Phase 4: User Story 2 - Cadastro com confirmação de e-mail (Priority: P1)

**Goal**: conta nova só entra no painel depois de confirmar o e-mail por código.

**Independent Test**: os passos da seção 2 do quickstart.

- [X] T015 [P] [US2] Criar o modelo `backend/AvaBot.Application/EmailTemplates/email-verification/` (`subject.txt`, `body.html`, `body.txt`) no layout da feature 025:
  - código em destaque e "vale por 15 minutos";
  - aviso "Se não foi você, ignore este e-mail.";
  - incluir o modelo no `README.md` dos modelos e no csproj, se os recursos forem listados lá.
- [X] T016 [US2] Criar `backend/AvaBot.Application/Services/EmailVerificationService.cs` (e a interface), conforme R2 e `data-model.md`:
  - **`SendAsync(user)`**:
    - limites de 60 s e de 5 envios por hora;
    - invalida o código anterior;
    - gera o código com `RandomNumberGenerator` e grava o hash SHA-256 de `"{userId}:{code}"`, com validade de 15 minutos;
    - enfileira o e-mail.
  - **`ConfirmAsync(userId, code)`**:
    - compara com `FixedTimeEquals`;
    - errou: soma uma tentativa e invalida o código na 5ª;
    - acertou: grava `used_at` e `email_verified_at` e enfileira as boas-vindas uma única vez.
  - **`ChangeEmailAsync(userId, email)`**:
    - só para conta pendente;
    - devolve 409 se o e-mail já existe;
    - invalida o código e envia outro.
  - **`GetStatusAsync`**.
  - **Exceções tipadas**: limite, inválido, já confirmado e e-mail em uso.
  - **Logs**: nunca o código.
- [X] T017 [US2] Em `backend/AvaBot.Application/Services/UserService.cs`:
  - o `RegisterAsync` deixa de enfileirar as boas-vindas e chama `EmailVerificationService.SendAsync`;
  - uma falha no envio não desfaz a conta, porque a tela permite reenviar.
- [X] T018 [US2] Em `backend/AvaBot.API/Controllers/AuthController.cs`:
  - `GET me` e `PUT me` passam a usar `[Authorize(Policy="PendingEmail")]`;
  - criar `GET auth/email-verification`, `POST auth/email-verification/confirm`, `POST auth/email-verification/resend` e `PUT auth/email-verification/email`, com os status de `contracts/api.md` (200, 400, 409 e 429, com `dados`);
  - criar os validators FluentValidation do código (6 dígitos) e do e-mail;
  - o `PUT auth/me/password` continua exigindo o e-mail confirmado.
- [X] T019 [P] [US2] Atualizar os tipos e o service do frontend em `frontend/src/types/auth.ts` (`emailVerified`) e em `frontend/src/services/AuthService.ts` (os 4 endpoints novos), e incluir na store de autenticação as ações `confirmEmail`, `resendCode` e `changeEmail`.
- [X] T020 [US2] Criar `frontend/src/pages/auth/VerifyEmailPage.tsx` (rota `/confirmar-email`), seguindo `design/verify-email` e `contracts/ui.md`:
  - **Campo do código**: 6 caixas, aceita colar e envia sozinho quando completa.
  - **Erros**: as tentativas restantes e "Peça um novo código.".
  - **Reenvio**: contagem regressiva.
  - **"Trocar e-mail"**: formulário inline.
  - **"Sair"**: encerra a sessão.
  - **Sucesso**: vai ao `redirect` ou a `/admin`.
- [X] T021 [US2] Ajustar o cadastro e o login:
  - **`frontend/src/pages/auth/RegisterPage.tsx`**:
    - indicador "Etapa 1 de 2";
    - selo "Plano escolhido" quando a URL tem `?plano`;
    - depois do cadastro, vai a `/confirmar-email`, preservando o `redirect`.
  - **`frontend/src/pages/auth/LoginPage.tsx`**: com `emailVerified=false`, vai a `/confirmar-email`.
  - **`frontend/src/App.tsx`**: registrar a rota `/confirmar-email`.
- [X] T022 [US2] Fazer a conta pendente ir para a confirmação:
  - **`frontend/src/components/common/ProtectedRoute.tsx`**: com `user.emailVerified === false`, redireciona a `/confirmar-email?redirect=…`.
  - **Interceptador do cliente HTTP** (em `frontend/src/services/`): um 403 com `codigo:"email_not_verified"` atualiza o usuário e redireciona do mesmo jeito.

**Checkpoint**: uma conta nova só entra no painel depois de confirmar o e-mail, e as contas antigas entram direto.

---

## Phase 5: User Story 3 - Wizard do primeiro agente (Priority: P1)

**Goal**: uma conta sem agente cria o primeiro agente e contrata o plano pelo wizard.

**Independent Test**: os passos da seção 3 do quickstart.

**Depends on**: US2, para chegar ao painel com uma conta nova. O `PlanCards` vem da US1 (T010).

- [X] T023 [US3] Criar `frontend/src/pages/admin/FirstAgentWizardPage.tsx` (`/admin/comecar`), seguindo `design/first-agent-wizard`:
  - **Layout**: em foco, sem o menu lateral, com o logo, as etapas e "Sair".
  - **Etapa 1**:
    - nome obrigatório, descrição e imagem pronta opcionais;
    - "Continuar" chama `AgentService.create` sem `planKey`, recarrega os agentes e seleciona o agente criado.
  - **Etapa 2**:
    - `PlanCards`, com o plano de `signupPlan` pré-selecionado;
    - Gratuito: "Concluir" limpa o `signupPlan`, vai a `/admin` e mostra o aviso "Agente {nome} criado!";
    - plano pago: navega a `checkoutUrl({ tipo:'assinatura', agente, plano, ciclo, origem:'primeiro-agente' })`.
  - **`?etapa=plano`**: abre direto a etapa 2, com o agente já criado.
  - **Conta com agentes**: a página redireciona a `/admin`.
- [X] T024 [US3] Registrar a rota `/admin/comecar` dentro do `ProtectedRoute`, mas fora do `AdminLayout`, em `frontend/src/App.tsx`. Em `frontend/src/components/admin/layout/AdminLayout.tsx`, depois do `loadAgents()`, uma lista vazia redireciona a `/admin/comecar`, exceto em `/admin/account`.
- [X] T025 [US3] Adicionar `'primeiro-agente'` ao `CheckoutOrigin` e ao `CHECKOUT_ORIGINS` em `frontend/src/components/admin/payments/checkout/checkoutParams.ts`. Em `frontend/src/pages/admin/CheckoutPage.tsx` e `CheckoutLayout.tsx`, nessa origem:
  - **Cabeçalho**: o das 3 etapas do wizard, com "Pagamento" ativa e o modo foco.
  - **"Voltar"**: no 1º passo, vai a `/admin/comecar?etapa=plano`.
  - **Cartão aprovado**: limpa o `signupPlan` e vai a `/admin` com "Tudo pronto! Seu plano {Plano} está ativo.".
  - **PIX ou boleto**: "Ir para o painel" limpa o `signupPlan` e vai a `/admin`.

**Checkpoint**: o fluxo completo funciona — página principal → cadastro → confirmação → wizard → pagamento → painel.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T026 [P] O `qa-developer` cria os testes unitários em `backend/AvaBot.Tests/`:
  - **`EmailVerificationService`**:
    - geração: hash, nunca o código em claro;
    - validade de 15 minutos;
    - 5 tentativas e invalidação;
    - uso único;
    - limites de 60 s e 5 envios por hora (429);
    - troca de e-mail (409 e invalidação);
    - boas-vindas só na primeira confirmação.
  - **`EmailVerifiedRequirement`**: conta pendente recusada, confirmada aceita, cache só do positivo.
  - **`UserService.RegisterAsync`**: envia o código e não as boas-vindas.
  - **`AuthController`**: status e `dados` dos 4 endpoints.
- [X] T027 [P] O `qa-developer` cria os testes de API em `backend/AvaBot.Tests.API/`:
  - cadastro, depois `GET /agents` com 403 `email_not_verified`;
  - `GET auth/me` com 200 e `emailVerified=false`;
  - `resend` com 429 dentro de 60 s;
  - `confirm` com código errado (400 e `attemptsLeft`).
  - Esses testes só compilam no ambiente local.
- [X] T028 [P] O `analyst` atualiza a documentação:
  - `docs/` (autenticação e cadastro: confirmação por código, limites e bloqueio do painel; página principal e wizard do primeiro agente);
  - o README, se ele citar o cadastro.
- [ ] T029 Propor ao usuário a emenda PATCH da constitution (`/speckit.constitution`) que acrescenta `GET/POST/PUT auth/email-verification*` na linha "Endpoints" de Autenticação. É o follow-up do plano. Não editar a constitution diretamente.
- [X] T030 Rodar a verificação final:
  - `dotnet build` e `dotnet test AvaBot.Tests` (dentro de `backend/`);
  - `dotnet build AvaBot.Tests.API`;
  - `npx tsc -b`, `npm run lint` e `npm run build` (dentro de `frontend/`).
- [ ] T031 Rodar o `quickstart.md` em Homolog com o Sandbox. Essa tarefa é do usuário, depois do deploy.

---

## Dependencies & Execution Order

- **Setup (T001)**: o design bloqueia o visual de US1 (T010–T013), de US2 (T020) e de US3 (T023). O backend (Phase 2) pode começar em paralelo com o design.
- **Foundational (T002–T008)**: bloqueia US2 e US3 no backend.
- **US1**: depende só do T001 e de nenhuma mudança no backend. Pode ser entregue sozinha.
- **US2**: depende da Phase 2.
- **US3**: depende de US2 (fluxo de conta nova) e do T010 (`PlanCards`).
- **Polish**: depois das histórias. T026 e T027 podem começar logo depois de T016 e T018.

### Parallel Opportunities

- Junto com T001 (ux-designer): T002–T008 (dotnet-developer).
- Dentro da Phase 2: T005 e T006.
- US1: T009, T010 e T012 juntos; depois T011 e T013.
- US2: T015 e T019 junto com T016.
- Polish: T026, T027 e T028.

## Parallel Example: User Story 1

```text
Task: "T009 signupPlan.ts"
Task: "T010 PlanCards.tsx"
Task: "T012 ChannelsShowcase.tsx"
```

## Implementation Strategy

1. **MVP**: Setup, depois US1. Entrega a página principal mais curta e com preços, sem nenhuma mudança no backend.
2. **Segunda entrega**: Phase 2 e US2, a confirmação do e-mail, com a migração.
3. **Terceira entrega**: US3, o wizard com o pagamento reaproveitado.
4. **Fechamento**: Polish (testes, docs, verificação) e deploy em Homolog, só quando o usuário pedir.
