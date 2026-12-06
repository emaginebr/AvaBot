# Implementation Plan: Agentes compartilhados, convites e suspensão

**Branch**: `023-agent-members-invites` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/023-agent-members-invites/spec.md`

## Summary

O agente deixa de ter um dono exclusivo e passa a ter **membros** (tabela `avabot_agent_members`).
O dono continua em `owner_user_id` e é sempre membro.

**Acesso.** O isolamento, que hoje está todo no `AgentRepository` (filtro por `OwnerUserId`), passa
a filtrar por membro. Assim painel, MCP e todos os services ganham o acesso compartilhado sem mudar
cada ponto.

**Convites.** Ficam em `avabot_agent_invites`: link `/convite/<token>`, token guardado como hash
SHA-256 mais cópia cifrada pelo `ISecretProtector`, validade de 7 dias, aceite só pela conta do
email convidado e nenhum email enviado.

**Suspensão.** É o `status = 0` que já existe, agora só para o dono: `POST /agents/{id}/suspend` e
`/reactivate`, e o MCP `definir_agente_ativo` com a mesma regra.

**Exclusão.** Sai da API, do service, do repositório e do painel.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper,
`ISecretProtector` (AES-GCM, já existe), `System.Security.Cryptography` (SHA-256 e
`RandomNumberGenerator`), `ModelContextProtocol.AspNetCore` 2.2.0 (já na API). Frontend: React
Router 7, Zustand 5, Tailwind 4, sonner 2. **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Duas tabelas novas (`avabot_agent_members`, `avabot_agent_invites`), com
carga inicial dos membros a partir de `owner_user_id`. Migração `AddAgentMembersAndInvites`.
**Testing**: xUnit em `backend/AvaBot.Tests` (services, repositório com o provider em memória,
controllers, ferramentas MCP). API tests em `AvaBot.Tests.API` para o fluxo de convite (rodam só
com banco). Frontend: `npm run lint` e `npm test`.
**Target Platform**: API e frontend no cluster `do-nyc2-emagine-k8s` (deploy manual)
**Project Type**: webapp (backend + frontend)
**Performance Goals**: O filtro por membro é uma subconsulta com índice em
`avabot_agent_members(user_id)` e não muda a latência perceptível das telas.
**Constraints**:
- Nenhum acesso pode mudar na migração (SC-006).
- As respostas de convite inválido são indistinguíveis entre si (FR-014).
- O redirect pós-login aceita só caminhos internos.
- O token nunca fica legível no banco nem aparece em logs.
**Scale/Scope**:
- 2 entidades novas e 1 exceção nova.
- Cerca de 9 endpoints novos ou alterados e 2 removidos.
- 2 ferramentas/instruções MCP ajustadas.
- No frontend: 1 página nova (convite), 1 aba ou página nova (Membros), e ajustes em lista,
  configurações, login e cadastro.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Verificação | Status |
|---|---|---|
| I. Skills Obrigatórias | `dotnet-architecture` para `AgentMember`/`AgentInvite` (entidade, repositório, service, DTO, migração, DI). `react-architecture` adaptada a Zustand para types, service, store e hook de membros e convites. `dotnet-auth` só como referência (o login e o cadastro mudam apenas o redirect) | ✅ |
| II. Regras Gerais | Commits `fix:`. Testes de API e banco só no WSL2/CI. Docs em UPPER_SNAKE_CASE, se houver | ✅ |
| III. Estrutura | Backend em `backend/` e frontend em `frontend/`, sem pastas novas na raiz | ✅ |
| IV. Agentes | O `dotnet-developer` faz entidades, repositório, services, controllers, MCP e migração. O `frontend-react-developer` faz as telas. O `qa-developer` faz os testes. O `analyst` faz README/docs (seção de membros) | ✅ |
| V. Backend: banco | Tabelas `avabot_*` em snake_case. PK `{tabela}_pkey`, FKs `fk_*` com `ClientSetNull` (sem Cascade), timestamps sem timezone, `varchar` com tamanho, status `integer` | ✅ |
| V. Backend: segurança | O token do convite é tratado como segredo: hash para busca e cópia cifrada com `ISecretProtector`, nunca logado. O usuário vem sempre de `User.GetUserId()`. Os controllers têm `[Authorize]` e só o preview é `[AllowAnonymous]` | ✅ |
| V. Backend: **Isolamento** | A constitution diz que "todo dado de agente é da conta do dono (`owner_user_id`)". A feature muda isso para "dos membros do agente". **Exige emenda MINOR (2.0.1 → 2.1.0)** via `/speckit.constitution`, no mesmo PR | ⚠️ justificado (ver Complexity Tracking) |
| VI. Frontend | pt-BR, Zustand, Tailwind, sonner, `fetch` nativo, sem i18next nem Axios | ✅ |
| VII. Deploy | Sem mudança de infra. A migração roda na subida (`Database:MigrateOnStartup`). Deploy só manual | ✅ |

**Re-check pós-design**: ✅. O data model foi ajustado para `ClientSetNull` e para os tipos da
constitution. A única pendência é a emenda do isolamento, que já está prevista nas tarefas.

## Project Structure

### Documentation (this feature)

```text
specs/023-agent-members-invites/
├── plan.md
├── research.md          # R1–R10
├── data-model.md
├── quickstart.md
├── contracts/api.md     # REST + MCP
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.Domain/Models/            AgentMember.cs, AgentInvite.cs (novos); Agent.cs (+Members)
├── AvaBot.Domain/Enums/             AgentInviteStatus.cs (novo)
├── AvaBot.DTO/                      AgentMemberDTOs.cs (novo: AgentMemberInfo, AgentInviteInfo,
│                                    AgentInviteInsertInfo, InvitePreviewInfo); AgentDTOs.cs (+isOwner, ownerName)
├── AvaBot.Infra.Interfaces/Repository/  IAgentMemberRepository, IAgentInviteRepository (novos);
│                                    IAgentRepository (filtro por membro, −DeleteAsync)
├── AvaBot.Infra/Context/            AvaBotContext.cs (mapeamento das 2 tabelas)
├── AvaBot.Infra/Repository/         AgentMemberRepository, AgentInviteRepository (novos); AgentRepository
├── AvaBot.Infra/Migrations/         *_AddAgentMembersAndInvites.cs
├── AvaBot.Application/Services/      AgentMemberService, AgentInviteService (novos),
│                                    AgentOwnerRequiredException (nova); AgentService (create insere
│                                    membro, suspensão só do dono, −DeleteAsync); UserBootstrapService;
│                                    renomear ownerUserId → userId nos services
├── AvaBot.Application/              DependencyInjection.cs, Profiles (AgentProfile, novo AgentMemberProfile),
│                                    Validators (AgentInviteInsertInfoValidator)
├── AvaBot.API/Controllers/          AgentController (−Delete, −PATCH status, +suspend/reactivate),
│                                    AgentMemberController (members + invites), InviteController (preview/accept)
├── AvaBot.API/Mcp/                  McpServerInstructions, Tools/AgentTools (definir_agente_ativo)
├── AvaBot.Calibration/Local/        LocalRepositories (acompanhar as interfaces)
└── AvaBot.Tests/                    testes novos e ajustados

frontend/src/
├── types/                           agentMember.ts (novo); agent.ts (+isOwner, ownerName)
├── Services/                        AgentMemberService.ts, InviteService.ts (novos); AgentService.ts
│                                    (−delete, toggleStatus → suspend/reactivate)
├── stores/                          useAgentMemberStore.ts (novo)
├── pages/                           InvitePage.tsx (novo, /convite/:token); admin/AgentMembersPage.tsx (novo,
│                                    /admin/members); admin/AgentListPage.tsx, admin/AgentSettingsPage.tsx;
│                                    auth/LoginPage.tsx, auth/RegisterPage.tsx (?redirect=, email preenchido)
├── components/admin/                AdminSidebar (item Membros), AgentSelector (selo Dono/Compartilhado)
└── App.tsx                          rotas novas
```

**Structure Decision**: layout "multi" da constitution. As peças novas seguem os padrões das
features 016/017. As chaves MCP são o modelo para o token do convite.

## Sequência de implementação

1. **Fundação (backend)**: entidades, mapeamento, migração com carga inicial e repositórios. Filtro
   por membro no `AgentRepository`, criação do agente inserindo o membro e bootstrap dos órfãos.
   Depois disso os testes atuais passam com dono = único membro.
2. **US1** (membros veem e gerenciam): `isOwner`/`ownerName` no `AgentInfo` e selo na lista e no
   seletor.
3. **US2** (convites): service, controllers, validator, página `/convite/:token`, redirect do login e
   do cadastro, e área Membros com geração, cópia e cancelamento.
4. **US3** (suspensão): exceção do dono, rotas `suspend` e `reactivate`, MCP, rótulos e botão só para
   o dono.
5. **US4** (exclusão removida): backend, frontend, instruções MCP e testes.
6. **US5** (membros): listar, remover e sair.
7. **Polish**: emenda da constitution 2.1.0 (isolamento por membros), README/docs e `CLAUDE.md`.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|---|---|---|
| Emenda do isolamento ("dado de agente é da conta do dono") | A spec pede N usuários com acesso total ao agente | Manter só o dono contradiz o pedido. A emenda é MINOR e via `/speckit.constitution`, como manda a governança |
