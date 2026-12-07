# Implementation Plan: Emails transacionais (MailerSend)

**Branch**: `025-transactional-emails` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/025-transactional-emails/spec.md`

## Summary

O AvaBot passa a enviar emails transacionais pela MailerSend, seguindo a skill `dotnet-mailersend`.
O envio usa `IMailerSendAppService` sobre a API REST v1, com `IHttpClientFactory`, sem dependência
nova.

**Os emails**:
- recuperação de senha, com fluxo novo de "Esqueci minha senha": link de uso único, 1 hora, token só
  como hash e no fragmento da URL;
- convite por email, com o link copiável mantido e o painel informando se o email saiu;
- boas-vindas;
- avisos de senha trocada, agente suspenso e reativado, membro removido, membro saiu e convite
  aceito.

Todos são apenas avisos (decisão do usuário).

**Os modelos** ficam em `backend/AvaBot.Application/EmailTemplates/`:
- uma pasta por email, com assunto, HTML e texto;
- uma moldura comum;
- os arquivos entram como recurso embutido;
- um renderizador próprio codifica toda variável no HTML;
- um teste de contrato garante que nenhum campo falta.

**O envio**:
- os avisos e a recuperação saem por uma fila em memória com worker em segundo plano, então a ação
  principal nunca espera o provedor e a recuperação não revela pelo tempo se a conta existe;
- o convite é enviado na própria requisição, porque o painel mostra o resultado;
- sem token configurado, o envio fica desligado e é registrado no log.

## Technical Context

**Language/Version**:
- C# / .NET 9.0 (backend);
- TypeScript 6.x + React 19, com Vite 8 (frontend);
- YAML (GitHub Actions).

**Primary Dependencies**:
- ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper;
- `IHttpClientFactory` e `System.Threading.Channels` (BCL), `IOptions`;
- frontend com React Router 7, Zustand 5, Tailwind 4 e sonner 2.

**Nenhuma dependência nova.**

**Storage**: PostgreSQL.
- Uma tabela nova, `avabot_password_resets`, na migração `AddPasswordResets`.
- Nenhuma coluna nova em tabelas existentes.

**Testing**:
- xUnit + Moq nos novos testes de serviço, renderizador, dispatcher e controller. O
  `MailerSendAppService` usa um `HttpMessageHandler` falso.
- `AvaBot.Tests.API` ganha os casos de `auth/password/*`. Eles rodam só onde há banco; nesta
  máquina, não.
- Frontend: `npm run lint` e `npm run build`. O frontend não tem `npm test`.

**Target Platform**:
- API Linux em container, nos namespaces `avabot` e `avabot-homolog`;
- MailerSend via HTTPS de saída.

**Project Type**: web application (backend + frontend).

**Performance Goals**:
- o convite chega em até 1 minuto (SC-003);
- a criação de convite responde em até ~10 s no pior caso, que é o timeout da MailerSend;
- as demais ações não esperam o provedor.

**Constraints**:
- nenhum token ou link em log (constitution V);
- a ação principal nunca falha pelo email (FR-016);
- um destinatário por email (FR-017);
- a cota diária da MailerSend depende do plano (100 emails por dia no trial).

**Scale/Scope**:
- 9 modelos de email, 2 endpoints novos e 2 telas novas;
- volume baixo: dezenas de emails por dia.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Situação |
|---|---|
| I. Skills obrigatórias (`dotnet-architecture`, `dotnet-auth`, `react-architecture`) | ✅ Entidade, repositório, migração e DI pelo `dotnet-architecture`. Os endpoints de senha usam o `dotnet-auth` como referência, mantendo as rotas existentes. Service e tipos do frontend seguem o `react-architecture`. O cliente MailerSend segue a skill `dotnet-mailersend`. |
| II. Secrets fora do Git, logs e frontend | ✅ `MailerSend__ApiToken` só em secrets. O token de recuperação não é logado nem gravado, só o hash. O link vai no fragmento, então não entra nos logs de acesso (R4). |
| III. Estrutura do repositório | ✅ Tudo em `backend/` e `frontend/`. Os modelos ficam no projeto Application, em `backend/AvaBot.Application/EmailTemplates/`. |
| IV. Responsabilidades dos agentes | ✅ Ver a seção Responsabilidades abaixo. |
| V. Backend: EF Core, tabelas `avabot_`, `ClientSetNull`, `timestamp without time zone`, status em `integer` | ✅ `avabot_password_resets` segue as convenções (data-model). |
| V. Autenticação: "NÃO criar outros esquemas de login" e endpoints listados | ⚠️ **Emenda**. Não é um esquema novo: entram dois endpoints anônimos de recuperação que só trocam a senha, sem emitir token. Isso amplia a tabela de autenticação, então a constitution vai para a 2.3.0 (R11). |
| V. "Login inválido devolve sempre a mesma mensagem" | ✅ A recuperação estende a mesma regra: resposta e tempo iguais, exista ou não a conta (R3). |
| V. Segredos novos no banco cifrados com `ISecretProtector` | ✅ Não se aplica: o token de recuperação não é guardado nem cifrado, só o hash. O convite continua como está. |
| V. Variáveis de ambiente listadas | ⚠️ Entram `MailerSend__*`, `App__PublicUrl` e `Email__SubjectPrefix`, cobertas pela emenda 2.3.0. |
| V. "NÃO usar zTools" | ✅ Cliente HTTP próprio, conforme a skill. |
| VI. Frontend: `VITE_`, sem secrets | ✅ Nenhuma variável nova no frontend. Os links usam a URL configurada na API. |
| VII. Secrets `AVABOT_`, homologação com `AVABOT_HOMOLOG_*` e trava | ✅ `AVABOT_MAILERSEND_API_TOKEN` e `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN`, ambos opcionais. O de homologação entra na trava (R12). |
| VII. Cluster e secrets com confirmação explícita | ✅ Cadastrar os secrets e verificar o domínio ficam com o usuário. O plano não altera o cluster. |
| Commits `fix:` | ✅ |

**Resultado**: passa, com uma emenda MINOR planejada (2.2.0 → 2.3.0) que formaliza os endpoints de
recuperação, as variáveis e os secrets novos. Não há violação sem justificativa.

**Reavaliação pós-design**: o data-model e os contratos mantêm as linhas ✅. As duas linhas ⚠️
continuam cobertas pela emenda. A fila em memória (R3) não fere a constitution. A perda de emails
num reinício está documentada como limitação.

## Responsabilidades (constitution IV)

| Agente | Entrega |
|---|---|
| `dotnet-developer` | Cliente MailerSend; `EmailTemplates/` e o renderizador; fila e worker; `PasswordReset` com repositório e migração; mudanças em `UserService`, `AgentInviteService`, `AgentMemberService` e `AgentService`; endpoints e validadores; resposta `emailStatus`; DI e `IOptions` |
| `qa-developer` | Testes em `AvaBot.Tests` (MailerSend, renderizador, dispatcher, serviços e controllers) e casos novos em `AvaBot.Tests.API` |
| `frontend-react-developer` | `ForgotPasswordPage`, `ResetPasswordPage`, rotas, link no `LoginPage`, `AuthService` e toast do convite com `emailStatus` |
| `devops-engineer` | Chaves nos `appsettings.*.json`; secrets nos dois workflows (com a trava em homologação); `.env.prod.example`, `.env.homolog.example`, `.env.example` e `docker-compose.yml` |
| `analyst` | `docs/EMAILS.md` (lista de emails, gatilhos, modelos, configuração e limitações); README; `deploy/k8s/README.md` (secret novo) |
| constitution | Emenda 2.3.0 via `/speckit.constitution` |

## Project Structure

### Documentation (this feature)

```text
specs/025-transactional-emails/
├── plan.md
├── research.md              # R1–R12
├── data-model.md            # avabot_password_resets, modelos e campos, fila
├── quickstart.md
├── contracts/
│   ├── api.md               # auth/password/forgot|reset, emailStatus, efeitos e rotas do frontend
│   ├── email-templates.md   # pasta, sintaxe, codificação, teste de contrato, conteúdo
│   └── configuration.md     # chaves, valores por ambiente, secrets
├── checklists/requirements.md
└── tasks.md                 # gerado pelo /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── AvaBot.DTO/
│   ├── Settings/MailerSendSettings.cs             # NOVO (IOptions; ReplyToEmail, TimeoutSeconds = 10)
│   ├── MailerSend/MailerSendDtos.cs               # NOVO (envio simples, resultado, erro, supressão)
│   ├── UserDTOs.cs                                # + ForgotPasswordInfo, ResetPasswordInfo
│   └── AgentMemberDTOs.cs                         # + AgentInviteInfo.EmailStatus
├── AvaBot.Domain/
│   ├── Models/PasswordReset.cs                    # NOVO
│   └── Enums/PasswordResetStatus.cs               # NOVO
├── AvaBot.Infra.Interfaces/
│   ├── AppServices/IMailerSendAppService.cs       # NOVO
│   ├── AppServices/MailerSendException.cs         # NOVO
│   └── Repository/IPasswordResetRepository.cs     # NOVO
├── AvaBot.Infra/
│   ├── AppServices/MailerSendAppService.cs        # NOVO
│   ├── Repository/PasswordResetRepository.cs      # NOVO
│   ├── Context/AvaBotContext.cs                   # + DbSet e mapeamento
│   └── Migrations/*_AddPasswordResets.cs          # NOVO
├── AvaBot.Application/
│   ├── AvaBot.Application.csproj                  # + EmbeddedResource EmailTemplates
│   ├── EmailTemplates/                            # NOVO: README, _layout.*, 9 pastas × 3 arquivos
│   ├── DependencyInjection.cs                     # + MailerSend, fila, worker, renderizador
│   └── Services/
│       ├── Email/EmailTemplate.cs                 # NOVO enum
│       ├── Email/EmailTemplateRenderer.cs         # NOVO (+ EmailTemplateException)
│       ├── Email/EmailLinkBuilder.cs              # NOVO (App:PublicUrl)
│       ├── Email/EmailMessage.cs                  # NOVO
│       ├── Email/EmailQueue.cs                    # NOVO (Channel limitado)
│       ├── Email/EmailDispatcher.cs               # NOVO (renderiza e envia; desligado sem token; log mascarado)
│       ├── Email/EmailDispatchBackgroundService.cs  # NOVO (worker com 3 tentativas)
│       ├── Email/EmailNotificationService.cs      # NOVO (um método por email; monta os campos)
│       ├── UserService.cs                         # + RequestPasswordResetAsync, ResetPasswordAsync; avisos
│       ├── AgentInviteService.cs                  # + envio síncrono do convite; aviso de aceite
│       ├── AgentMemberService.cs                  # + avisos de removido e saiu
│       └── AgentService.cs                        # + aviso de suspensão e reativação
├── AvaBot.API/
│   ├── Controllers/AuthController.cs              # + POST password/forgot, POST password/reset
│   ├── Controllers/AgentMemberController.cs       # + emailStatus e mensagens
│   ├── Validators/ForgotPasswordInfoValidator.cs  # NOVO
│   ├── Validators/ResetPasswordInfoValidator.cs   # NOVO
│   └── appsettings*.json                          # MailerSend, App:PublicUrl, Email:SubjectPrefix
├── AvaBot.Tests/                                  # testes novos e ajustes de construtores
└── AvaBot.Tests.API/Controllers/AuthControllerTest.cs  # + forgot/reset

frontend/src/
├── pages/auth/ForgotPasswordPage.tsx              # NOVO
├── pages/auth/ResetPasswordPage.tsx               # NOVO
├── pages/auth/LoginPage.tsx                       # link "Esqueci minha senha"
├── pages/admin/AgentMembersPage.tsx               # toast por emailStatus
├── Services/AuthService.ts (ou o equivalente)      # forgotPassword, resetPassword
├── types/ (UserTypes, AgentMemberTypes)           # tipos novos e emailStatus
└── App.tsx                                        # rotas /esqueci-senha e /redefinir-senha

.github/workflows/deploy-prod.yml                  # + AVABOT_MAILERSEND_API_TOKEN (opcional)
.github/workflows/deploy-homolog.yml               # + AVABOT_HOMOLOG_MAILERSEND_API_TOKEN (opcional, na trava)
.env.prod.example · .env.homolog.example · .env.example · docker-compose.yml
docs/EMAILS.md                                     # NOVO
README.md · deploy/k8s/README.md · CLAUDE.md
.specify/memory/constitution.md                    # emenda 2.3.0
```

**Structure Decision**:
- **Camadas existentes**: o envio segue as camadas que o projeto já usa. Os DTOs vão para
  `AvaBot.DTO`, a interface e a exceção para `Infra.Interfaces`, e o cliente HTTP para `Infra`. A
  regra de negócio (modelos, fila e notificações) fica nos serviços do `AvaBot.Application`, onde
  já estão `UserService`, `AgentInviteService` e os demais.
- **Pasta de modelos**: `EmailTemplates/` fica dentro do projeto que a usa, como recurso embutido.
- **Arquivo fora do commit**: `appsettings.Development.json` tem alterações do usuário e não entra
  no commit (ver Notes). `docker-compose.yml` e `.env.example` estão limpos e recebem só a variável
  nova.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Fila em memória com worker, em vez de envio direto | A ação principal não pode esperar nem falhar pelo provedor (FR-016). A recuperação não pode revelar pelo tempo de resposta se a conta existe (FR-002, SC-002). A suspensão avisa N membros. | Envio síncrono em tudo: a suspensão fica lenta e a recuperação vira oráculo de contas. Outbox no banco: migração, polling e limpeza a mais para avisos de baixo volume. |
| Renderizador de modelos próprio | Codificação obrigatória de todo campo no HTML (FR-014) sem dependência nova | Razor, Scriban ou Handlebars.Net: dependência nova para trocar campos simples. Templates no painel da MailerSend: tiram os modelos do repositório, contra o pedido. |

## Notes

- **Arquivo com mudanças do usuário**: `appsettings.Development.json` está modificado e não
  versionado nesta feature. As chaves novas têm padrão na base (`appsettings.json`), então
  Development funciona sem tocar no arquivo. O trecho de Development do contrato de configuração é
  opcional e não vai para commit.
- **Desvio da spec**: o cenário 2 da US2 foi ajustado ao comportamento da feature 023. Renovar um
  convite mantém o mesmo link e reenvia o email (R8).
- **Limitações documentadas**:
  - emails na fila se perdem num reinício do pod (R3);
  - sessões abertas continuam válidas depois da redefinição de senha (R10).
