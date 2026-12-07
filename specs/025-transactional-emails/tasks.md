---
description: "Lista de tarefas da feature 025: emails transacionais (MailerSend)"
---

# Tasks: Emails transacionais (MailerSend)

**Input**: documentos de design em `specs/025-transactional-emails/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ (api, email-templates,
configuration), quickstart.md

**Tests**: incluídos. A spec pede um teste automatizado que acuse campo faltando nos modelos (US6,
cenário 3), e o plano e o quickstart listam os testes de serviço, renderizador, dispatcher e
controller. Os testes de `AvaBot.Tests.API` precisam de banco e não rodam nesta máquina.

**Organization**: tarefas agrupadas por user story. Todos os comandos .NET rodam de dentro de
`backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência de tarefa incompleta)
- **[Story]**: a user story da tarefa (US1 a US6)

## Regras que valem para todas as tarefas

- Nunca logar token de recuperação, token de convite, link com token, corpo do email nem o
  `MailerSend:ApiToken`. Email no log sempre mascarado (`r***@dominio`) ou pelo id do usuário (R9).
- Uma falha de email nunca derruba nem desfaz a ação principal (FR-016). Só o convite é síncrono.
- Um destinatário por email (FR-017).
- **Não** commitar `backend/AvaBot.API/appsettings.Development.json` nem os demais arquivos com
  mudanças do usuário. As chaves novas têm padrão no `appsettings.json`.
- Commits com prefixo `fix:`.

---

## Phase 1: Setup

**Purpose**: emenda da constitution, recurso embutido e configuração.

- [X] T001 Emendar a constitution de 2.2.0 para 2.3.0 via `/speckit.constitution` em `.specify/memory/constitution.md`, conforme research R11: `dotnet-mailersend` nas skills de apoio do backend; `POST auth/password/forgot` e `POST auth/password/reset` (anônimos, sem emitir token) na tabela de autenticação; a regra do token de recuperação (só hash SHA-256, no fragmento `#` do link, nunca logado); as variáveis `MailerSend__ApiToken`, `MailerSend__ApiUrl`, `MailerSend__FromEmail`, `MailerSend__FromName`, `MailerSend__ReplyToEmail`, `MailerSend__TimeoutSeconds`, `App__PublicUrl` e `Email__SubjectPrefix` na tabela do backend; os secrets opcionais `AVABOT_MAILERSEND_API_TOKEN` e `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` (este na trava de valor igual ao de produção); a pasta `backend/AvaBot.Application/EmailTemplates/`. LAST_AMENDED_DATE=2026-12-06, pt-BR com acentuação.
- [X] T002 [P] Adicionar `<ItemGroup><EmbeddedResource Include="EmailTemplates\**\*.html;EmailTemplates\**\*.txt" /></ItemGroup>` em `backend/AvaBot.Application/AvaBot.Application.csproj` e criar a pasta `backend/AvaBot.Application/EmailTemplates/`.
- [X] T003 [P] Adicionar as seções `MailerSend` (`ApiToken: ""`, `ApiUrl: "https://api.mailersend.com/v1/"`, `FromEmail: "nao-responda@avabot.net"`, `FromName: "AvaBot"`, `ReplyToEmail: ""`, `TimeoutSeconds: 10`), `App` (`PublicUrl: "https://avabot.net"`) e `Email` (`SubjectPrefix: ""`) em `backend/AvaBot.API/appsettings.json`, conforme `contracts/configuration.md`.
- [X] T004 [P] Sobrescrever por ambiente: `backend/AvaBot.API/appsettings.Homolog.json` (`App:PublicUrl` = `https://homolog.avabot.net`, `MailerSend:FromName` = `AvaBot (Homologação)`, `Email:SubjectPrefix` = `[Homologação] `) e `backend/AvaBot.API/appsettings.Docker.json` (`App:PublicUrl` = `http://localhost:5173`, `FromName` = `AvaBot (Docker)`, `SubjectPrefix` = `[Docker] `). Não tocar em `appsettings.Development.json`.

---

## Phase 2: Foundational (bloqueia todas as user stories)

**Purpose**: cliente MailerSend, renderizador, links, fila, worker e o serviço de notificações.

**⚠️ CRITICAL**: nenhuma user story começa antes desta fase.

### Cliente MailerSend (skill `dotnet-mailersend`, só envio simples)

- [X] T005 [P] Criar `MailerSendSettings` (`ApiToken`, `ApiUrl`, `FromEmail`, `FromName`, `ReplyToEmail`, `TimeoutSeconds` = 10, propriedade `IsEnabled` = token não vazio; `SectionName = "MailerSend"`) em `backend/AvaBot.DTO/Settings/MailerSendSettings.cs`.
- [X] T006 [P] Criar os DTOs snake_case do envio simples (`MailerSendEmailRequest` com `from`, `to[]`, `reply_to`, `subject`, `html`, `text`; `MailerSendRecipient`; `MailerSendSendResult` com `MessageId` e `Warnings`; `MailerSendErrorResponse` com `message` e `errors`) com `[JsonPropertyName]` em `backend/AvaBot.DTO/MailerSend/MailerSendDtos.cs`.
- [X] T007 [P] Criar `MailerSendException` (`StatusCode`, `IsTransient` para 429, 5xx e timeout, `RetryAfterSeconds`, `IsSuppressed`; mensagem sem token nem corpo) em `backend/AvaBot.Infra.Interfaces/AppServices/MailerSendException.cs`.
- [X] T008 [P] Criar `IMailerSendAppService` com `Task<MailerSendSendResult> SendAsync(MailerSendEmailRequest request, CancellationToken ct)` em `backend/AvaBot.Infra.Interfaces/AppServices/IMailerSendAppService.cs`.
- [X] T009 Implementar `MailerSendAppService` em `backend/AvaBot.Infra/AppServices/MailerSendAppService.cs`: `IHttpClientFactory` com cliente nomeado `"MailerSend"` (BaseAddress `ApiUrl`, `Authorization: Bearer`, timeout `TimeoutSeconds`), `POST email`; 202 lê `x-message-id`; 202 com `warnings` de supressão vira `MailerSendException` com `IsSuppressed`; 401/403/422 viram exceção não transitória; 429 lê `retry-after`; 5xx e `TaskCanceledException` por timeout viram transitória. Nunca logar o token nem o corpo. Depende de T005–T008.
- [X] T010 [P] Testar `MailerSendAppService` com `HttpMessageHandler` falso em `backend/AvaBot.Tests/Infra/MailerSendAppServiceTest.cs`: 202 com `x-message-id`, supressão, 401, 403, 422, 429 com `retry-after`, 500 e timeout; o cabeçalho `Authorization` e o JSON snake_case enviados.

### Renderizador e links

- [X] T011 [P] Criar o enum `EmailTemplate` (Welcome, PasswordReset, PasswordChanged, AgentInvite, InviteAccepted, AgentSuspended, AgentReactivated, MemberRemoved, MemberLeft) com um método de extensão que devolve a pasta (`welcome`, `password-reset`, ...) e o mapa de campos obrigatórios de cada um, conforme a tabela do data-model, em `backend/AvaBot.Application/Services/Email/EmailTemplate.cs`.
- [X] T012 [P] Criar `EmailFormatting` (`TimeZoneId = "America/Sao_Paulo"`, `FormatDateTime(DateTime utc)` → `06/12/2026 às 14:30`, `MaskEmail(string)` → `r***@dominio`) em `backend/AvaBot.Application/Services/Email/EmailFormatting.cs`. Tratar o id de fuso também no formato Windows, para os testes locais.
- [X] T013 [P] Criar `EmailMessage` (record: `Template`, `ToEmail`, `ToName`, `Fields` como `IReadOnlyDictionary<string,string>`, `UserId` opcional) e o enum `EmailSendOutcome` (Sent, Disabled, Failed) em `backend/AvaBot.Application/Services/Email/EmailMessage.cs`.
- [X] T014 [P] Criar `EmailLinkBuilder` em `backend/AvaBot.Application/Services/Email/EmailLinkBuilder.cs`: lê `App:PublicUrl` (sem `/` final) e monta `Panel()` (`/admin`), `PasswordReset(token)` (`/redefinir-senha#<token>`), `ForgotPassword()` (`/esqueci-senha`), `Invite(token)` (`/convite/<token>`), `Members(agentId)` (`/admin/members`, a rota existente de membros) e `Settings(agentId)` (`/admin/settings`). Conferir as rotas exatas em `frontend/src/App.tsx`.
- [X] T015 Implementar `EmailTemplateRenderer` e `EmailTemplateException` em `backend/AvaBot.Application/Services/Email/EmailTemplateRenderer.cs`, conforme `contracts/email-templates.md`: lê os recursos `AvaBot.Application.EmailTemplates.<pasta com - trocado por _>.<arquivo>` do assembly (com cache); acrescenta `appName`, `appUrl` e `year`; `{{campo}}` com `WebUtility.HtmlEncode` no HTML e cru no texto; no assunto remove `\r`/`\n` e aplica `Email:SubjectPrefix`; `{{{content}}}` só na moldura; `{{title}}` = assunto renderizado; lança `EmailTemplateException` para arquivo ausente, campo sem valor e `{{` sem fechar. Devolve `RenderedEmail(Subject, Html, Text)`. Depende de T002, T011.
- [X] T016 [P] Criar a moldura `backend/AvaBot.Application/EmailTemplates/_layout.html` (600 px, tabelas, CSS inline, fontes de sistema, logo em texto "AvaBot" na cor `#3668fc`, botão com `#1f45f1`, rodapé "Você recebeu este email porque tem uma conta no AvaBot." + `{{appUrl}}`, recebe `{{title}}` e `{{{content}}}`) e `backend/AvaBot.Application/EmailTemplates/_layout.txt` (assinatura e rodapé, recebe `{{{content}}}`).

### Fila, envio e worker

- [X] T017 Criar `EmailQueue` (singleton, `Channel.CreateBounded<EmailMessage>(1000)` com `FullMode = DropWrite`; `bool TryEnqueue(EmailMessage)` com log de aviso quando cheia; `ChannelReader` para o worker) em `backend/AvaBot.Application/Services/Email/EmailQueue.cs`. Depende de T013.
- [X] T018 Implementar `EmailDispatcher` em `backend/AvaBot.Application/Services/Email/EmailDispatcher.cs`: `Task<EmailSendOutcome> SendAsync(EmailMessage, CancellationToken)` renderiza, monta o `MailerSendEmailRequest` (remetente, `reply_to` só se configurado, um destinatário) e chama `IMailerSendAppService`. Sem token: devolve `Disabled` e loga `email não enviado: envio desligado ({Template}, userId=…)`. Loga sucesso com `x-message-id` e falha com status, `IsTransient` e email mascarado. Relança `MailerSendException` transitória para o worker decidir; erro de modelo vira `Failed`. Depende de T009, T015, T017.
- [X] T019 Implementar `EmailDispatchBackgroundService : BackgroundService` em `backend/AvaBot.Application/Services/Email/EmailDispatchBackgroundService.cs`: lê a fila, cria um escopo por mensagem, chama o dispatcher, tenta até 3 vezes em falha transitória esperando `RetryAfterSeconds` (máx. 60 s) ou 5 s, não repete 401/403/422 nem erro de modelo, nunca deixa exceção derrubar o loop. Depende de T018.
- [X] T020 Criar `IEmailNotificationService` e `EmailNotificationService` em `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs`, inicialmente vazio de métodos de email (cada user story acrescenta o seu); recebe `EmailQueue`, `EmailDispatcher`, `EmailLinkBuilder` e `ILogger`; método interno `Enqueue(EmailMessage)` que nunca lança. Depende de T014, T017, T018.
- [X] T021 Registrar no `backend/AvaBot.Application/DependencyInjection.cs`: `Configure<MailerSendSettings>` na seção `MailerSend`; `AddHttpClient("MailerSend")`; `IMailerSendAppService` → `MailerSendAppService`; `EmailTemplateRenderer`, `EmailLinkBuilder` e `EmailQueue` como singleton; `EmailDispatcher` e `IEmailNotificationService` como scoped; `AddHostedService<EmailDispatchBackgroundService>()`. Depende de T009, T015–T020.
- [X] T022 [P] Testar o dispatcher e o worker em `backend/AvaBot.Tests/Application/Services/Email/EmailDispatcherTest.cs`: envio desligado sem token (nenhuma chamada HTTP, resultado `Disabled`), sucesso, falha não transitória sem nova tentativa (422), transitória com até 3 tentativas, fila cheia descarta sem exceção, log sem token nem link. Usar um modelo de teste mínimo ou o renderizador real com campos de exemplo.

**Checkpoint**: `dotnet build` passa; um email pode ser posto na fila e o worker o envia (ou registra "envio desligado").

---

## Phase 3: User Story 1 - Recuperar a senha esquecida (Priority: P1) 🎯 MVP

**Goal**: "Esqueci minha senha" no login, email com link de uso único válido por 1 hora, redefinição
que libera o bloqueio e avisa que a senha foi trocada.

**Independent Test**: pedir a recuperação de uma conta existente, abrir o link, definir a senha nova
e entrar com ela; a antiga deixa de funcionar e chega o aviso de senha trocada (quickstart, seção 2).

### Testes da US1

- [X] T023 [P] [US1] Testes de `UserService` em `backend/AvaBot.Tests/Application/Services/UserServiceTest.cs`: pedido para conta ativa cria o link (hash, não o token), cancela os pendentes e põe `PasswordReset` na fila; email sem conta e conta inativa não criam nada; 4º pedido na hora não cria link; redefinição com token válido grava a senha, marca `Used`, remove as chaves `login-fail:{email}` e `login-lock:{email}` do cache e põe `PasswordChanged` na fila; token usado, cancelado, vencido, com formato errado ou inexistente falha com a mesma mensagem. Ajustar o construtor nos testes existentes.
- [X] T024 [P] [US1] Testes dos validadores em `backend/AvaBot.Tests/API/Validators/PasswordResetValidatorsTest.cs`: email vazio, inválido e com mais de 260 caracteres; token vazio; senha com menos de 8 e mais de 128.
- [X] T025 [P] [US1] Testes do controller em `backend/AvaBot.Tests/API/Controllers/AuthControllerTest.cs`: `forgot` devolve 200 com a mensagem neutra em todos os casos; `reset` devolve 200 no sucesso e 400 com "Link inválido ou expirado. Peça um novo." no link inválido.
- [X] T026 [P] [US1] Testes de API em `backend/AvaBot.Tests.API/Controllers/AuthControllerTest.cs` (arquivo novo): `POST auth/password/forgot` com email existente e inexistente (mesma resposta) e `POST auth/password/reset` com token inválido (400). Rodam só onde há banco.

### Implementação da US1

- [X] T027 [P] [US1] Criar o enum `PasswordResetStatus` (Pending = 1, Used = 2, Cancelled = 3) em `backend/AvaBot.Domain/Enums/PasswordResetStatus.cs`.
- [X] T028 [P] [US1] Criar a entidade `PasswordReset` em `backend/AvaBot.Domain/Models/PasswordReset.cs`, conforme o data-model: `Prefix = "avabot_pwd_"`, `ExpectedLength = 54`, `ValidityHours = 1`, `MaxRequestsPerHour = 3`, `GenerateToken()`, `ComputeHash(token)` (SHA-256, hex minúsculo) e `HasExpectedFormat(token)` no mesmo padrão de `AgentInvite`, `IsUsableAt(now)`, navegação `User`.
- [X] T029 [P] [US1] Criar `IPasswordResetRepository<TModel>` com `AddAsync`, `GetByTokenHashAsync` (com `User`), `CountCreatedSinceAsync(userId, since)`, `CancelPendingAsync(userId, now)` e `UpdateAsync` em `backend/AvaBot.Infra.Interfaces/Repository/IPasswordResetRepository.cs`.
- [X] T030 [US1] Mapear `avabot_password_resets` no `backend/AvaBot.Infra/Context/AvaBotContext.cs`: `DbSet<PasswordReset>`, PK `avabot_password_resets_pkey`, colunas snake_case, `token_hash varchar(64)` com índice único `ix_avabot_password_resets_token_hash`, índice `ix_avabot_password_resets_user_id_created_at`, `status integer DEFAULT 1`, datas `timestamp without time zone`, FK `fk_user_password_reset` com `ClientSetNull`. Depende de T027, T028.
- [X] T031 [US1] Implementar `PasswordResetRepository` em `backend/AvaBot.Infra/Repository/PasswordResetRepository.cs` e registrá-lo no `backend/AvaBot.Application/DependencyInjection.cs`. Depende de T029, T030.
- [X] T032 [US1] Gerar a migração `AddPasswordResets` com `dotnet ef migrations add AddPasswordResets --project AvaBot.Infra --startup-project AvaBot.API` (de dentro de `backend/`), conferir o arquivo em `backend/AvaBot.Infra/Migrations/` e atualizar `backend/avabot.sql` se o projeto o mantém em dia. Depende de T030.
- [X] T033 [P] [US1] Criar o modelo `backend/AvaBot.Application/EmailTemplates/password-reset/` (`subject.txt`: "Redefina sua senha do AvaBot"; `body.html` e `body.txt` com `{{userName}}`, botão "Definir senha nova" para `{{resetUrl}}`, o link em texto abaixo do botão, "o link vale por {{validityMinutes}} minutos e só pode ser usado uma vez; se não foi você, ignore este email").
- [X] T034 [P] [US1] Criar o modelo `backend/AvaBot.Application/EmailTemplates/password-changed/` (`subject.txt`: "Sua senha do AvaBot foi alterada"; corpo com `{{userName}}`, `{{changedAt}}` e "se não foi você, recupere a senha agora" com link para `{{forgotUrl}}`).
- [X] T035 [P] [US1] Adicionar `ForgotPasswordInfo` (`Email`) e `ResetPasswordInfo` (`Token`, `NewPassword`) em `backend/AvaBot.DTO/UserDTOs.cs`.
- [X] T036 [US1] Acrescentar `EnqueuePasswordReset(User, string token)` e `EnqueuePasswordChanged(User, DateTime changedAtUtc)` no `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` (campos conforme o data-model; `validityMinutes` = 60). Depende de T020, T033, T034.
- [X] T037 [US1] Em `backend/AvaBot.Application/Services/UserService.cs`, adicionar `RequestPasswordResetAsync(string email)` (normaliza com `User.NormalizeEmail`; conta inexistente ou inativa não faz nada; acima de 3 na última hora não faz nada; senão cancela os pendentes, grava o hash e enfileira o email; nunca lança por causa do email) e `ResetPasswordAsync(string token, string newPassword)` (confere formato, busca pelo hash, exige `IsUsableAt` e conta ativa, grava a senha com `IPasswordHasher`, marca `Used` com `used_at`, remove `login-fail:{email}` e `login-lock:{email}` do `IMemoryCache`, enfileira `PasswordChanged`; link inválido lança uma exceção própria, ex. `InvalidPasswordResetTokenException`). Injetar `IPasswordResetRepository` e `IEmailNotificationService`. Depende de T031, T036.
- [X] T038 [P] [US1] Criar `ForgotPasswordInfoValidator` em `backend/AvaBot.API/Validators/ForgotPasswordInfoValidator.cs` e `ResetPasswordInfoValidator` em `backend/AvaBot.API/Validators/ResetPasswordInfoValidator.cs`, conforme as validações do data-model.
- [X] T039 [US1] Adicionar `[AllowAnonymous] POST password/forgot` e `[AllowAnonymous] POST password/reset` em `backend/AvaBot.API/Controllers/AuthController.cs`, com as respostas e mensagens de `contracts/api.md` (forgot sempre 200 neutro; reset 200 ou 400 "Link inválido ou expirado. Peça um novo."; 500 com mensagem genérica). Depende de T037, T038.
- [X] T040 [P] [US1] Adicionar os tipos `ForgotPasswordRequest` e `ResetPasswordRequest` em `frontend/src/types/auth.ts` e os métodos `forgotPassword(email)` e `resetPassword(token, newPassword)` em `frontend/src/Services/AuthService.ts`.
- [X] T041 [US1] Criar `frontend/src/pages/auth/ForgotPasswordPage.tsx` no visual de `LoginPage.tsx`: campo de email, envio, depois mostra sempre a mensagem neutra e o link "Voltar para o login". Depende de T040.
- [X] T042 [US1] Criar `frontend/src/pages/auth/ResetPasswordPage.tsx`: lê o token de `location.hash`, o tira da barra com `history.replaceState`, pede senha nova e confirmação (mínimo 8), no sucesso vai para `/login` com toast; link inválido mostra a mensagem e "Pedir outro link" para `/esqueci-senha`. Depende de T040.
- [X] T043 [US1] Registrar as rotas públicas `/esqueci-senha` e `/redefinir-senha` em `frontend/src/App.tsx` e trocar "Esqueceu a senha? Fale com o suporte." pelo link "Esqueci minha senha" para `/esqueci-senha` em `frontend/src/pages/auth/LoginPage.tsx`. Depende de T041, T042.

**Checkpoint**: a recuperação funciona de ponta a ponta; com envio desligado, o log mostra "envio desligado" sem o link.

---

## Phase 4: User Story 2 - Receber o convite por email (Priority: P1)

**Goal**: o convidado recebe o email com o link de aceite; o painel diz se o email saiu; quem
convidou é avisado do aceite.

**Independent Test**: convidar um email, conferir que chega o email com o mesmo link do painel e que
aceitar por ele funciona; com token inválido, o convite é criado e o painel manda copiar o link
(quickstart, seção 3, passos 1, 2 e 7).

### Testes da US2

- [X] T044 [P] [US2] Testes em `backend/AvaBot.Tests/Application/Services/AgentInviteServiceTest.cs`: criação envia o convite de forma síncrona e devolve `Sent`; renovação reenvia com o mesmo token; `Failed` e `Disabled` não desfazem o convite; aceite enfileira `InviteAccepted` para quem convidou (só se a conta estiver ativa). Ajustar construtores.
- [X] T045 [P] [US2] Testes em `backend/AvaBot.Tests/API/Controllers/AgentMemberControllerTest.cs`: `emailStatus` e as mensagens de criado e renovado para `sent`, `failed` e `disabled`, com 201/200 inalterados.

### Implementação da US2

- [X] T046 [P] [US2] Criar o modelo `backend/AvaBot.Application/EmailTemplates/agent-invite/` (`subject.txt`: "{{inviterName}} convidou você para administrar o agente {{agentName}}"; corpo com botão "Aceitar convite" para `{{acceptUrl}}`, link em texto, validade `{{expiresAt}}` e "entre ou crie a conta com este email").
- [X] T047 [P] [US2] Criar o modelo `backend/AvaBot.Application/EmailTemplates/invite-accepted/` (`subject.txt`: "{{memberName}} aceitou o convite para o agente {{agentName}}"; corpo com `{{inviterName}}`, `{{memberName}}`, `{{memberEmail}}` e botão "Ver membros" para `{{membersUrl}}`).
- [X] T048 [P] [US2] Adicionar `EmailStatus` (`string?`, `"sent"`, `"failed"` ou `"disabled"`) em `AgentInviteInfo` em `backend/AvaBot.DTO/AgentMemberDTOs.cs`.
- [X] T049 [US2] Acrescentar `Task<EmailSendOutcome> SendAgentInviteAsync(...)` (síncrono pelo `EmailDispatcher`, nunca lança: exceção vira `Failed`) e `EnqueueInviteAccepted(...)` no `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs`. Depende de T020, T046, T047.
- [X] T050 [US2] Em `backend/AvaBot.Application/Services/AgentInviteService.cs`: depois de criar ou renovar, chamar `SendAgentInviteAsync` com o token (o gerado ou o decifrado de `TokenEncrypted`) e devolver o resultado junto com (Invite, Token, Created); no `AcceptAsync`, enfileirar `InviteAccepted` para quem convidou, se a conta estiver ativa. Depende de T049.
- [X] T051 [US2] Em `backend/AvaBot.API/Controllers/AgentMemberController.cs`, preencher `emailStatus` e usar as mensagens de `contracts/api.md` para criado/renovado × sent/failed/disabled, mantendo 201 e 200. `GET agents/{id}/invites` devolve `emailStatus: null`. Depende de T048, T050.
- [X] T052 [P] [US2] Adicionar `emailStatus?: 'sent' | 'failed' | 'disabled' | null` no tipo do convite em `frontend/src/types/agentMember.ts`.
- [X] T053 [US2] Em `frontend/src/pages/admin/AgentMembersPage.tsx`, usar `emailStatus` no toast da criação: `sent` → sucesso com a mensagem da API; `failed`/`disabled` → aviso, mantendo o link visível para copiar. Depende de T052.

**Checkpoint**: US1 e US2 funcionam de forma independente.

---

## Phase 5: User Story 3 - Boas-vindas ao criar a conta (Priority: P2)

**Goal**: email de boas-vindas no cadastro, só de aviso.

**Independent Test**: criar uma conta e conferir o email com o nome e o link do painel; a conta entra
logada como hoje (quickstart, seção 2, passo 1).

- [X] T054 [P] [US3] Teste em `backend/AvaBot.Tests/Application/Services/UserServiceTest.cs`: `RegisterAsync` enfileira `Welcome` com `userName` e `panelUrl`; falha no email não afeta o cadastro. Teste em `backend/AvaBot.Tests/Application/Services/UserBootstrapServiceTest.cs`: o administrador inicial não recebe email.
- [X] T055 [P] [US3] Criar o modelo `backend/AvaBot.Application/EmailTemplates/welcome/` (`subject.txt`: "Bem-vindo ao AvaBot"; corpo com `{{userName}}`, botão "Abrir o painel" para `{{panelUrl}}` e três passos: criar o agente, enviar documentos e publicar no site ou no Telegram).
- [X] T056 [US3] Acrescentar `EnqueueWelcome(User)` no `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` e chamá-lo no fim de `RegisterAsync` em `backend/AvaBot.Application/Services/UserService.cs`. Conferir que `backend/AvaBot.Application/Services/UserBootstrapService.cs` não passa por esse caminho (ou não dispara o email). Depende de T020, T055.

---

## Phase 6: User Story 4 - Aviso de suspensão e reativação (Priority: P2)

**Goal**: todos os membros, inclusive o dono, recebem um email individual quando o agente é suspenso
ou reativado; a suspensão continua imediata.

**Independent Test**: suspender um agente com dois membros e conferir os dois avisos; reativar e
conferir o aviso de reativação (quickstart, seção 3, passos 3 e 4).

- [X] T057 [P] [US4] Testes em `backend/AvaBot.Tests/Application/Services/AgentServiceTest.cs`: `SetActiveAsync` que muda o status enfileira um email por membro (inclusive o dono), com o modelo certo; chamada idempotente (status igual) não enfileira nada; falha no email não desfaz a suspensão. Ajustar construtores.
- [X] T058 [P] [US4] Criar o modelo `backend/AvaBot.Application/EmailTemplates/agent-suspended/` (`subject.txt`: "O agente {{agentName}} foi suspenso"; corpo com `{{userName}}`, `{{actorName}}`, `{{changedAt}}`, "parou de atender no site, no widget, no Telegram e no WhatsApp; os dados foram mantidos", "só o dono pode reativar" e link para `{{settingsUrl}}`).
- [X] T059 [P] [US4] Criar o modelo `backend/AvaBot.Application/EmailTemplates/agent-reactivated/` (`subject.txt`: "O agente {{agentName}} voltou a atender"; corpo com `{{userName}}`, `{{actorName}}`, `{{changedAt}}` e link para `{{settingsUrl}}`).
- [X] T060 [US4] Acrescentar `EnqueueAgentStatusChanged(agent, actor, members, bool active)` no `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` (uma `EmailMessage` por membro ativo) e chamá-lo em `SetActiveAsync` em `backend/AvaBot.Application/Services/AgentService.cs` só quando o status muda. Assim os endpoints `suspend`/`reactivate` e a ferramenta MCP `definir_agente_ativo` avisam do mesmo jeito. Depende de T020, T058, T059.

---

## Phase 7: User Story 5 - Outros avisos de acesso (Priority: P3)

**Goal**: avisos de senha trocada pela tela da conta, membro removido e membro saiu.

**Independent Test**: trocar a senha na conta, remover um membro e sair de um agente; conferir cada
aviso no destinatário certo (quickstart, seção 3, passos 5 e 6).

- [X] T061 [P] [US5] Testes em `backend/AvaBot.Tests/Application/Services/AgentMemberServiceTest.cs` (`RemoveAsync` enfileira `MemberRemoved` para o removido; `LeaveAsync` enfileira `MemberLeft` para o dono) e em `backend/AvaBot.Tests/Application/Services/UserServiceTest.cs` (`ChangePasswordAsync` enfileira `PasswordChanged`). Ajustar construtores.
- [X] T062 [P] [US5] Criar o modelo `backend/AvaBot.Application/EmailTemplates/member-removed/` (`subject.txt`: "Seu acesso ao agente {{agentName}} foi removido"; corpo com `{{userName}}` e `{{actorName}}`, sem botão).
- [X] T063 [P] [US5] Criar o modelo `backend/AvaBot.Application/EmailTemplates/member-left/` (`subject.txt`: "{{memberName}} saiu do agente {{agentName}}"; corpo com `{{ownerName}}`, `{{memberEmail}}` e botão "Ver membros" para `{{membersUrl}}`).
- [X] T064 [US5] Acrescentar `EnqueueMemberRemoved(...)` e `EnqueueMemberLeft(...)` no `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` e chamá-los em `RemoveAsync` e `LeaveAsync` em `backend/AvaBot.Application/Services/AgentMemberService.cs`. Depende de T020, T062, T063.
- [X] T065 [US5] Em `ChangePasswordAsync` de `backend/AvaBot.Application/Services/UserService.cs`, enfileirar `PasswordChanged` depois do sucesso (reusa T036). Depende de T036, T037.

---

## Phase 8: User Story 6 - Modelos editáveis numa pasta do projeto (Priority: P2)

**Goal**: a pasta de modelos documentada e um teste de contrato que cobre os 9 modelos.

**Independent Test**: alterar o texto de um modelo, rodar os testes e disparar o email; o texto novo
chega. Tirar um campo dos dados faz o teste falhar.

> Depende das fases 3 a 7, porque o teste percorre todos os modelos. O renderizador já existe desde
> a fase 2.

- [X] T066 [US6] Teste de contrato em `backend/AvaBot.Tests/Application/Services/Email/EmailTemplateRendererTest.cs`, conforme `contracts/email-templates.md`: para cada valor de `EmailTemplate`, renderizar com os campos de exemplo, conferir que nenhum `{{` sobrou, que cada campo obrigatório aparece no HTML e no texto, que `<script>alert(1)</script>` sai codificado no HTML e cru no texto, que `\r\n` some do assunto, que o prefixo do assunto é aplicado e que tirar um campo lança `EmailTemplateException`. Conferir também que todas as pastas de `EmailTemplates/` correspondem a um valor do enum.
- [X] T067 [P] [US6] Escrever `backend/AvaBot.Application/EmailTemplates/README.md`: estrutura, sintaxe (`{{campo}}`, `{{{content}}}` só na moldura), campos de cada modelo, regras visuais, como pré-visualizar e como rodar o teste de contrato.

---

## Phase 9: Polish & Cross-Cutting

- [X] T068 [P] Em `.github/workflows/deploy-prod.yml`, incluir o par `MailerSend__ApiToken:AVABOT_MAILERSEND_API_TOKEN` na montagem do Secret do cluster, opcional (vazio fica de fora), sem logar o valor.
- [X] T069 [P] Em `.github/workflows/deploy-homolog.yml`, incluir `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` no `env` dos passos que leem os secrets, o par `MailerSend__ApiToken:AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` na montagem do Secret (opcional) e o par com `AVABOT_MAILERSEND_API_TOKEN` na trava de valor igual ao de produção, aplicada só quando os dois estão preenchidos.
- [X] T070 [P] Atualizar `.env.prod.example` (`AVABOT_MAILERSEND_API_TOKEN=` com comentário), `.env.homolog.example` (`AVABOT_HOMOLOG_MAILERSEND_API_TOKEN=`), `.env.example` (`MAILERSEND_API_TOKEN=` opcional) e `docker-compose.yml` (`MailerSend__ApiToken: ${MAILERSEND_API_TOKEN:-}` no serviço da API). Não tocar em `.env` nem `.env.prod`.
- [X] T071 [P] Escrever `docs/EMAILS.md`: lista dos 9 emails, quando cada um sai e para quem, a pasta de modelos, configuração por ambiente, secrets, pré-requisitos da MailerSend (domínio verificado, token por ambiente, saída do trial) e as limitações (fila perdida num reinício; sessões abertas continuam válidas após redefinir a senha) (FR-018).
- [X] T072 [P] Atualizar `README.md` (emails transacionais e recuperação de senha) e `deploy/k8s/README.md` (secret opcional `MailerSend__ApiToken` em produção e homologação).
- [X] T073 Rodar `dotnet build` e `dotnet test AvaBot.Tests` de dentro de `backend/` e corrigir o que falhar.
- [X] T074 Rodar `npm run lint` e `npm run build` de dentro de `frontend/` e corrigir o que falhar.
- [ ] T075 Validar localmente conforme `quickstart.md`, seção 1: API sem token, pedir a recuperação de uma conta existente e conferir o log "envio desligado" sem link nem token. As seções 2 a 5 dependem de um token da MailerSend e ficam com o usuário.

---

## Dependencies & Execution Order

### Fases

- **Setup (1)**: sem dependências. T001 (constitution) pode correr junto com o resto.
- **Foundational (2)**: depende de T002–T003; bloqueia todas as user stories.
- **US1 (3)** e **US2 (4)**: P1; dependem só da fase 2 e são independentes entre si.
- **US3 (5)** e **US4 (6)**: P2; dependem só da fase 2.
- **US5 (7)**: P3; depende da fase 2 e, em T065, de T036/T037 (US1).
- **US6 (8)**: depende de todos os modelos (fases 3 a 7).
- **Polish (9)**: T068–T072 podem começar depois da fase 1; T073–T075 no fim.

### Arquivos compartilhados (rodar em sequência)

- `EmailNotificationService.cs`: T020 → T036 → T049 → T056 → T060 → T064.
- `UserService.cs`: T037 → T056 → T065.
- `UserServiceTest.cs`: T023 → T054 → T061.
- `DependencyInjection.cs`: T021 → T031.

### Dentro de cada story

Testes junto com a implementação (escrever e ver falhar antes, quando der) → modelos e DTOs →
`EmailNotificationService` → serviço → controller → frontend.

## Parallel Examples

**Fase 2**: T005, T006, T007, T008, T011, T012, T013, T014 e T016 em paralelo; depois T009 e T015;
depois T017 → T018 → T019 → T020 → T021; T010 e T022 em paralelo com a implementação.

**US1**: T027, T028, T029, T033, T034, T035, T038 e T040 em paralelo; depois T030 → T031/T032 →
T036 → T037 → T039; no frontend, T041 e T042 em paralelo, depois T043.

**US2**: T046, T047, T048 e T052 em paralelo; depois T049 → T050 → T051; T053 depois de T052.

**US4 e US5**: os modelos (T058, T059, T062, T063) em paralelo.

**Polish**: T068 a T072 em paralelo.

## Implementation Strategy

### MVP (US1)

1. Fases 1 e 2.
2. Fase 3 (recuperação de senha).
3. Validar com o quickstart (seções 1 e 2): é o email que mais resolve, porque hoje quem esquece a
   senha perde o acesso.

### Entrega incremental

1. MVP (US1) → US2 (convite por email) completam o P1.
2. US3 e US4 (boas-vindas e suspensão), depois US5.
3. US6 fecha o teste de contrato e o README dos modelos.
4. Polish: pipelines, `.env` de exemplo, documentação e validação.

### Responsabilidades (constitution IV)

| Agente | Tarefas |
|---|---|
| constitution | T001 |
| `dotnet-developer` | T002, T005–T009, T011–T021, T027–T039, T046–T051, T055–T056, T058–T060, T062–T065, T067 |
| `qa-developer` | T010, T022–T026, T044–T045, T054, T057, T061, T066, T073 |
| `frontend-react-developer` | T040–T043, T052–T053, T074 |
| `devops-engineer` | T003–T004, T068–T070 |
| `analyst` | T071–T072 |

## Notes

- Nada vai para produção sem confirmação explícita. Os secrets do GitHub, a verificação do domínio
  na MailerSend e o deploy ficam com o usuário.
- `appsettings.Development.json`, `.env` e `.env.prod` não entram no commit.
- Marcar cada tarefa como `[X]` ao concluir.
