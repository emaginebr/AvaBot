# Tasks: Agentes compartilhados, convites e suspensão

**Input**: Design documents from `specs/023-agent-members-invites/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, quickstart.md

**Tests**: incluídos. O projeto mantém testes unitários por service, controller e ferramenta MCP
(`backend/AvaBot.Tests`), e a feature muda a regra de acesso de todo o sistema.

**Convenções**:
- Comandos .NET rodam de dentro de `backend/`.
- Commits usam `fix:`.
- Responsáveis: o backend é do `dotnet-developer` (skill `dotnet-architecture`); o frontend é do
  `frontend-react-developer` (skill `react-architecture` adaptada ao Zustand); os testes são do
  `qa-developer`; a documentação é do `analyst`.
- Mensagens ao usuário em pt-BR com acentuação. Comentários e identificadores seguem o código
  existente.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 Registrar a linha de base em `specs/023-agent-members-invites/quickstart.md`, seção "Linha de base": rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/` e anotar erros, avisos e quantidade de testes aprovados.

---

## Phase 2: Foundational (bloqueia todas as histórias)

**Objetivo**: introduzir membros e convites no modelo e trocar o isolamento de "dono" para
"membro", sem mudar o comportamento. Depois da migração, cada agente tem o dono como único membro.

- [X] T002 [P] Criar a entidade `AgentMember` (`AgentId`, `UserId`, `InvitedByUserId?`, `CreatedAt`, navegações `Agent`, `User`, `InvitedBy`) em `backend/AvaBot.Domain/Models/AgentMember.cs`.
- [X] T003 [P] Criar o enum `AgentInviteStatus` (`Pending = 1`, `Accepted = 2`, `Cancelled = 3`) em `backend/AvaBot.Domain/Enums/AgentInviteStatus.cs`.
- [X] T004 [P] Criar a entidade `AgentInvite` em `backend/AvaBot.Domain/Models/AgentInvite.cs` com:
  - os campos de `data-model.md`;
  - `const Prefix = "avabot_inv_"`, `ExpectedLength = 54` e `ValidityDays = 7`;
  - os métodos estáticos `GenerateToken()`, `ComputeHash(token)` e `HasExpectedFormat(token)`, copiando o padrão de `McpAccessKey`;
  - `IsPendingAt(DateTime now)`, que vale `Status == Pending && ExpiresAt > now`.
- [X] T005 Adicionar a coleção `Members` em `backend/AvaBot.Domain/Models/Agent.cs` e atualizar o comentário de `OwnerUserId`: dono = quem suspende e remove membros.
- [X] T006 Mapear `avabot_agent_members` e `avabot_agent_invites` em `backend/AvaBot.Infra/Context/AvaBotContext.cs`, conforme `data-model.md`:
  - snake_case, PK `{tabela}_pkey` e FKs `fk_*` com `DeleteBehavior.ClientSetNull`;
  - índice em `avabot_agent_members(user_id)`;
  - índice único em `token_hash`;
  - índice único parcial `(agent_id, email) WHERE status = 1`.
- [X] T007 Gerar a migração com `dotnet ef migrations add AddAgentMembersAndInvites --project AvaBot.Infra --startup-project AvaBot.API` em `backend/AvaBot.Infra/Migrations/`. No `Up`, acrescentar no fim o SQL de carga inicial dos membros de `data-model.md`.
- [X] T008 [P] Criar `IAgentMemberRepository` (`IsMemberAsync`, `AddAsync`, `RemoveAsync`, `ListByAgentAsync` com `User`) em `backend/AvaBot.Infra.Interfaces/Repository/IAgentMemberRepository.cs` e implementar em `backend/AvaBot.Infra/Repository/AgentMemberRepository.cs`.
- [X] T009 [P] Criar `IAgentInviteRepository` (`GetByTokenHashAsync`, `GetPendingAsync(agentId, email)`, `ListPendingByAgentAsync(agentId, now)`, `GetByIdAsync(agentId, inviteId)`, `AddAsync`, `UpdateAsync`) em `backend/AvaBot.Infra.Interfaces/Repository/IAgentInviteRepository.cs` e implementar em `backend/AvaBot.Infra/Repository/AgentInviteRepository.cs`.
- [X] T010 Mudar o filtro de acesso em `backend/AvaBot.Infra.Interfaces/Repository/IAgentRepository.cs` e `backend/AvaBot.Infra/Repository/AgentRepository.cs`:
  - `GetAllByOwnerAsync` passa a se chamar `GetAllByMemberAsync`, com `Include(Owner)`;
  - `GetByIdAsync(id, userId)` e `GetBySlugAsync(slug, userId)` passam a filtrar por `a.Members.Any(m => m.UserId == userId)`;
  - `AddAsync` passa a inserir o `AgentMember` do dono na mesma gravação;
  - `AssignOwnerToOrphansAsync` passa a inserir também os membros dos órfãos.
- [X] T011 Renomear o parâmetro `ownerUserId` para `userId` nos services e interfaces que só repassam o usuário ao repositório (`AgentService`, `KnowledgeFileService`, `PowerBIService`, `SessionQueryService`, `TelegramService`, `WhatsappService` e as interfaces deles em `backend/AvaBot.Application/` e `backend/AvaBot.Infra.Interfaces/`) e atualizar os chamadores (controllers e `backend/AvaBot.API/Mcp/`). Não mudar o comportamento. — Feito nos 6 services, no `McpCaller` e no `AgentRepository`. Também `GetOwnedBy*` → `GetAccessibleBy*` no `AgentService`.
- [X] T012 Atualizar `backend/AvaBot.Calibration/Local/LocalRepositories.cs` às interfaces novas e alteradas, com implementações vazias ou em memória.
- [X] T013 Registrar `AgentMemberRepository` e `AgentInviteRepository` em `backend/AvaBot.Application/DependencyInjection.cs`.
- [X] T014 Ajustar os testes existentes ao novo filtro: os fakes e setups em `backend/AvaBot.Tests/` que criam agente com `OwnerUserId` passam a criar também o `AgentMember` do dono. Rodar `dotnet test AvaBot.Tests`: deve dar a mesma contagem da linha de base, sem falhas. — Os testes mockam o repositório, então só mudou o nome `GetAllByMemberAsync`. Resultado: 579/579.
- [ ] T015 [P] Teste de repositório em `backend/AvaBot.Tests/Infra/Repository/AgentRepositoryMembershipTest.cs` (EF em memória):
  - um membro não dono acha o agente por id e por slug;
  - quem não é membro recebe `null`;
  - `AddAsync` cria o membro dono;
  - `AssignOwnerToOrphansAsync` cria os membros. — **Não feito.** O projeto de testes não tem provider EF em memória, e adicioná-lo seria uma dependência nova (fora do plano). O filtro por membro fica coberto pelos testes de API com banco (T054).

**Checkpoint**: build e testes verdes. Comportamento idêntico ao de antes, com o dono como único
membro.

---

## Phase 3: User Story 1 — Vários usuários gerenciam o mesmo agente (P1) 🎯 MVP

**Objetivo**: membros veem o agente com o papel indicado, no painel e no MCP.
**Teste independente**: inserir um membro direto no banco ou no teste. Ele lista o agente, edita e
usa o MCP; quem não é membro recebe 404.

- [X] T016 [P] [US1] Adicionar `isOwner` (bool) e `ownerName` (string?) a `AgentInfo` em `backend/AvaBot.DTO/AgentDTOs.cs`.
- [X] T017 [US1] Preencher `isOwner` (`agent.OwnerUserId == userId`) e `ownerName` (`agent.Owner?.Name`) nas respostas de agente do painel em `backend/AvaBot.Application/Profiles/AgentProfile.cs` e `backend/AvaBot.API/Controllers/AgentController.cs`. O mapeamento recebe o `userId` do chamador via `opts.Items` ou um ajuste depois do map.
- [X] T018 [P] [US1] Teste em `backend/AvaBot.Tests/Application/Services/AgentServiceTest.cs`: um membro não dono consegue `GetById`, `Update` e `GetAll`, e quem não é membro recebe "não encontrado". — Com o repositório mockado, a regra de membro é do repositório. O teste cobre `isOwner`/`ownerName` (`AgentControllerTest.GetAll_ShouldMarkOwnedAndSharedAgents`) e o dono gravado na criação.
- [ ] T019 [P] [US1] Teste em `backend/AvaBot.Tests/API/Mcp/AgentToolsTest.cs`: `listar_agentes` e `obter_agente` com a chave de um membro não dono enxergam o agente compartilhado. — **Não feito como descrito.** No MCP a visibilidade vem do mesmo repositório (mockado nos testes). Em troca: teste de `definir_agente_ativo` negado a membro não dono e teste das instruções do MCP (T046).
- [X] T020 [P] [US1] Adicionar `isOwner: boolean` e `ownerName: string | null` ao tipo do agente em `frontend/src/types/agent.ts`.
- [X] T021 [US1] Mostrar o selo "Dono" ou "Compartilhado" (com "de {ownerName}") na tabela de `frontend/src/pages/admin/AgentListPage.tsx` e no `frontend/src/components/admin/AgentSelector.tsx`.

**Checkpoint**: o acesso compartilhado funciona com membros inseridos manualmente.

---

## Phase 4: User Story 2 — Convidar outro usuário por link (P1)

**Objetivo**: um membro gera um link copiável e o convidado aceita com a conta do email convidado.
**Teste independente**: quickstart, seção 3.

### Backend

- [X] T022 [P] [US2] Criar os DTOs `AgentInviteInsertInfo { email }`, `AgentInviteInfo` e `InvitePreviewInfo` (campos de `contracts/api.md`, com `[JsonPropertyName]` em camelCase) em `backend/AvaBot.DTO/AgentMemberDTOs.cs`.
- [X] T023 [P] [US2] Criar o validator `AgentInviteInsertInfoValidator` (email obrigatório e válido, até 260 caracteres, mensagens em pt-BR) em `backend/AvaBot.API/Validators/AgentInviteInsertInfoValidator.cs`.
- [X] T024 [US2] Criar `IAgentInviteService` e `AgentInviteService` em `backend/AvaBot.Application/Services/AgentInviteService.cs` (interface em `backend/AvaBot.Infra.Interfaces/AppServices/` ou junto dos services, seguindo o padrão existente):
  - `CreateAsync(agentId, userId, email)`:
    - exige que o chamador seja membro (senão 404) e normaliza o email;
    - recusa quem já é membro com "Esta pessoa já tem acesso ao agente";
    - se houver um pendente no prazo, renova `expires_at` e devolve o mesmo token (decifrado);
    - se houver um pendente vencido, marca-o como cancelado e cria outro;
    - um convite novo guarda o hash e a cópia cifrada com `ISecretProtector`.
  - `ListPendingAsync(agentId, userId)`: devolve os tokens decifrados.
  - `CancelAsync(agentId, inviteId, userId)`: `status = 3`, `token_encrypted = null`.
  - `GetPreviewAsync(token)`: confere o formato e depois o hash; qualquer falha lança `KeyNotFoundException("Convite inválido ou expirado")`.
  - `AcceptAsync(token, userId)`:
    - exige usuário ativo e email igual; senão lança `AgentInviteEmailMismatchException` com "Este convite foi enviado para outro email";
    - insere o membro com `InvitedByUserId`, a menos que já seja membro;
    - grava `status = 2`, `accepted_*` e `token_encrypted = null`.
  - Nunca logar o token.
- [X] T025 [US2] Criar `AgentMemberController` (`[Authorize]`, `[Route("agents/{id:long}")]`) com `GET invites`, `POST invites` (201 para novo, 200 para renovado) e `DELETE invites/{inviteId:long}` em `backend/AvaBot.API/Controllers/AgentMemberController.cs`, no padrão de erros do `AgentController`.
- [X] T026 [US2] Criar `InviteController` (`[Route("invites")]`) em `backend/AvaBot.API/Controllers/InviteController.cs`:
  - `[AllowAnonymous] GET {token}`, que responde 404 genérico;
  - `[Authorize] POST {token}/accept`, que responde 403 se o email for diferente e devolve `AgentInfo`.
- [X] T027 [US2] Registrar `AgentInviteService` e o validator em `backend/AvaBot.Application/DependencyInjection.cs` e criar os mapeamentos em `backend/AvaBot.Application/Profiles/AgentMemberProfile.cs`. — DI registrado. O mapeamento de `AgentMemberInfo`/`AgentInviteInfo` ficou manual no controller, sem `AgentMemberProfile`: os campos dependem de quem pede (`isOwner`) e do token decifrado.
- [X] T028 [P] [US2] Testes em `backend/AvaBot.Tests/Application/Services/AgentInviteServiceTest.cs`:
  - criar;
  - renovar um pendente;
  - recusar quem já é membro;
  - não membro cria (404);
  - preview válido e inválido (formato, inexistente, expirado, cancelado, aceito: mesma mensagem);
  - aceitar (membro criado com `InvitedBy`);
  - aceitar com email diferente;
  - aceitar com email em outra caixa ou com espaços;
  - aceitar já sendo membro (idempotente);
  - cancelar;
  - `token_encrypted` vazio depois de aceito ou cancelado.
- [X] T029 [P] [US2] Testes de controller em `backend/AvaBot.Tests/API/Controllers/AgentMemberControllerTest.cs` e `backend/AvaBot.Tests/API/Controllers/InviteControllerTest.cs` (códigos 200/201/400/403/404 de `contracts/api.md`).

### Frontend

- [X] T030 [P] [US2] Criar os tipos `AgentMember`, `AgentInvite` e `InvitePreview` em `frontend/src/types/agentMember.ts`.
- [X] T031 [P] [US2] Criar `frontend/src/Services/AgentMemberService.ts` (`listInvites`, `createInvite`, `cancelInvite`, e `listMembers`, `removeMember`, `leave` para a US5) e `frontend/src/Services/InviteService.ts` (`preview` sem token de auth, `accept`), com `fetch` nativo como em `AgentService.ts`.
- [X] T032 [US2] Criar o store `frontend/src/stores/useAgentMemberStore.ts` (Zustand): convites e membros do agente selecionado, `loading` e as ações dos services.
- [X] T033 [US2] Criar a página `frontend/src/pages/admin/AgentMembersPage.tsx` (rota `/admin/members`, agente do `useAgentStore`):
  - formulário de email com o botão "Gerar convite";
  - o link `${window.location.origin}/convite/${token}` com o botão "Copiar" (`navigator.clipboard`, toast do sonner);
  - a lista de convites pendentes (email, quem convidou, validade, "Copiar link", "Cancelar");
  - um aviso de que nenhum email é enviado.
  - Adicionar o item "Membros" em `frontend/src/components/admin/AdminSidebar.tsx`.
- [X] T034 [US2] Criar a página pública `frontend/src/pages/InvitePage.tsx` (rota `/convite/:token`):
  - carrega o preview e, se o convite for inválido, mostra "Convite inválido ou expirado";
  - logado com o email convidado: botão "Aceitar", que leva a `/admin` com o agente selecionado e um toast;
  - logado com outro email: aviso e botão "Sair e entrar com {email}";
  - sem login: botões "Entrar" e "Criar conta", que apontam para `/login?redirect=/convite/{token}` e `/register?redirect=/convite/{token}&email={email}`.
- [X] T035 [US2] Aceitar `?redirect=` em `frontend/src/pages/auth/LoginPage.tsx` e `frontend/src/pages/auth/RegisterPage.tsx`:
  - só aceitar caminhos que começam com `/` e não com `//`; senão, ir para `/admin`;
  - no cadastro, `?email=` preenche o campo de email.
- [X] T036 [US2] Registrar as rotas `/convite/:token` (pública) e `/admin/members` (protegida) em `frontend/src/App.tsx`.

**Checkpoint**: convite de ponta a ponta (quickstart, seção 3).

---

## Phase 5: User Story 3 — Dono suspende e reativa (P2)

**Objetivo**: suspender e reativar viram exclusividade do dono.
**Teste independente**: quickstart, seção 4.

- [X] T037 [P] [US3] Criar `AgentOwnerRequiredException : InvalidOperationException` (mensagem padrão "Só o dono do agente pode suspendê-lo") em `backend/AvaBot.Application/Services/AgentOwnerRequiredException.cs`.
- [X] T038 [US3] Em `backend/AvaBot.Application/Services/AgentService.cs`:
  - trocar `ToggleStatusAsync` por `SuspendAsync(id, userId)` e `ReactivateAsync(id, userId)`, ambos idempotentes;
  - `SuspendAsync`, `ReactivateAsync` e `SetActiveAsync` lançam `AgentOwnerRequiredException` quando `agent.OwnerUserId != userId`;
  - atualizar a interface do service.
- [X] T039 [US3] Em `backend/AvaBot.API/Controllers/AgentController.cs`, substituir `PATCH {id}/status` por `POST {id}/suspend` e `POST {id}/reactivate`. Capturar `AgentOwnerRequiredException` antes de `InvalidOperationException` e responder 403.
- [X] T040 [US3] Em `backend/AvaBot.API/Mcp/Tools/AgentTools.cs`, nova descrição de `definir_agente_ativo` (contracts/api.md, seção MCP). A regra de dono vem do service.
- [X] T041 [P] [US3] Testes em `backend/AvaBot.Tests/Application/Services/AgentServiceTest.cs`, `backend/AvaBot.Tests/API/Controllers/AgentControllerTest.cs` e `backend/AvaBot.Tests/API/Mcp/AgentToolsTest.cs`:
  - o dono suspende e reativa (idempotente);
  - um membro não dono recebe exceção, 403 e erro MCP;
  - quem não é membro recebe 404;
  - a suspensão mantém documentos e membros.
- [X] T042 [US3] Em `frontend/src/Services/AgentService.ts`, trocar `toggleStatus` por `suspend(id)` e `reactivate(id)`.
- [X] T043 [US3] Em `frontend/src/pages/admin/AgentListPage.tsx` e `frontend/src/pages/admin/AgentSettingsPage.tsx`:
  - rótulos "Ativo" e "Suspenso";
  - botões "Suspender" e "Reativar" só quando `isOwner`, com confirmação via modal (skill `react-modal`) explicando que o agente para de atender mas mantém os dados;
  - para quem não é dono, só o selo do estado.

**Checkpoint**: só o dono suspende; os canais param e os dados continuam.

---

## Phase 6: User Story 4 — Exclusão deixa de existir (P2)

**Objetivo**: nenhum caminho exclui um agente.
**Teste independente**: quickstart, seção 5.

- [X] T044 [US4] Remover `[HttpDelete("{id:long}")] Delete` de `backend/AvaBot.API/Controllers/AgentController.cs`, `DeleteAsync` do `AgentService` e da interface dele, e `DeleteAsync` de `IAgentRepository` e `AgentRepository`. Remover `DeleteChunksByAgentIdAsync` só se não restar outro uso (`grep`).
- [X] T045 [US4] Atualizar a regra (1) em `backend/AvaBot.API/Mcp/McpServerInstructions.cs`, que passa a dizer "agentes não são excluídos; só o dono pode suspender (definir_agente_ativo)".
- [X] T046 [US4] Remover os testes de exclusão de agente em `backend/AvaBot.Tests/` e `backend/AvaBot.Tests.API/Controllers/AgentControllerTest.cs`. Acrescentar em `backend/AvaBot.Tests/API/Mcp/` uma asserção de que as instruções do MCP não citam exclusão pelo painel.
- [X] T047 [US4] Remover `AgentService.delete` de `frontend/src/Services/AgentService.ts`, e o botão, o modal e o handler de exclusão de `frontend/src/pages/admin/AgentListPage.tsx` e `frontend/src/pages/admin/AgentSettingsPage.tsx`.

**Checkpoint**: `grep -rn "Excluir agente\|DeleteAsync(long id" backend frontend/src` não acha nada do agente.

---

## Phase 7: User Story 5 — Gerenciar membros (P3)

**Objetivo**: listar membros; o dono remove membros e os demais podem sair.
**Teste independente**: quickstart, seção 6.

- [X] T048 [P] [US5] Criar o DTO `AgentMemberInfo` (`userId`, `name`, `email`, `isOwner`, `joinedAt`) em `backend/AvaBot.DTO/AgentMemberDTOs.cs`.
- [X] T049 [US5] Criar `IAgentMemberService` e `AgentMemberService` em `backend/AvaBot.Application/Services/AgentMemberService.cs`:
  - `ListAsync(agentId, userId)`, só para membros;
  - `RemoveAsync(agentId, memberUserId, userId)`: só o dono; remover o dono dá 400 "O dono não pode ser removido"; usar `AgentOwnerRequiredException` com a mensagem "Só o dono do agente pode remover membros";
  - `LeaveAsync(agentId, userId)`: o dono recebe 400 "O dono não pode sair do agente".
  - Registrar no DI.
- [X] T050 [US5] Adicionar ao `AgentMemberController` as rotas `GET members`, `DELETE members/me` (declarada antes de `members/{userId:long}`) e `DELETE members/{userId:long}` em `backend/AvaBot.API/Controllers/AgentMemberController.cs`.
- [X] T051 [P] [US5] Testes em `backend/AvaBot.Tests/Application/Services/AgentMemberServiceTest.cs` e casos no `AgentMemberControllerTest.cs`:
  - listar;
  - o dono remove um membro, que perde o acesso;
  - um membro não dono tenta remover (403);
  - remover o dono (400);
  - sair;
  - o dono tenta sair (400).
- [X] T052 [US5] Em `frontend/src/pages/admin/AgentMembersPage.tsx`:
  - lista de membros (nome, email, selo "Dono");
  - "Remover" só para o dono e nunca na própria linha;
  - "Sair do agente" para quem não é o dono, com modal de confirmação; ao sair, recarrega a lista de agentes e limpa a seleção.

**Checkpoint**: todas as histórias funcionam de forma independente.

---

## Phase 8: Polish & Cross-Cutting

- [X] T053 Emendar a constitution via `/speckit.constitution`: o isolamento passa a ser "todo dado de agente é dos membros do agente (`avabot_agent_members`); o dono (`owner_user_id`) suspende e remove membros; agentes não são excluídos". Versão MINOR 2.0.1 → 2.1.0, em `.specify/memory/constitution.md`.
- [X] T054 [P] Testes de API (só com banco: WSL2/CI) em `backend/AvaBot.Tests.API/Controllers/AgentMemberControllerTest.cs`: convite → cadastro → aceite → acesso, suspensão por membro (403) e por dono. Não rodar no Windows, conforme a memória "sem banco local". — Escritos (`AgentMemberControllerTest` e suspensão/exclusão em `AgentControllerTest` do `AvaBot.Tests.API`); compilam, mas **não rodados** (sem banco nesta máquina).
- [X] T055 [P] Documentar membros, convites e suspensão no `README.md` (seção de funcionalidades e rotas) e em `docs/` se houver um documento de usuários ou autenticação (agente `analyst`).
- [X] T056 Rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`, e `npm run lint` e `npm test` em `frontend/`. Comparar com a linha de base do T001 e registrar o resultado em `quickstart.md`. — Backend: 0 erros, 12 avisos (iguais à linha de base), 618 testes aprovados. Frontend: `tsc` ok, `npm run build` ok, `npm run lint` só com os 8 problemas antigos (nenhum em arquivo da feature). Não existe script `npm test` no frontend.
- [ ] T057 Validar a migração e o fluxo completo do quickstart (seções 2 a 6) num ambiente com banco (WSL2) antes do PR. Deploy só com confirmação do usuário. — **Pendente**: precisa de banco (WSL2/CI).

---

## Dependencies & Execution Order

- **Setup (T001)** → **Foundational (T002–T015)** bloqueia tudo.
- **US1 (T016–T021)**: depende só da Foundational. É o MVP.
- **US2 (T022–T036)**: depende da Foundational. Usa `isOwner` da US1 só para exibição, então pode
  rodar em paralelo à US1 se os campos já existirem.
- **US3 (T037–T043)**: depende da Foundational. O frontend usa `isOwner` (T020).
- **US4 (T044–T047)**: independente. Toca `AgentController`, `AgentListPage` e `AgentSettingsPage`,
  então deve ir em sequência com a US3, nos mesmos arquivos.
- **US5 (T048–T052)**: depende de `AgentMemberController` e `AgentMembersPage` da US2.
- **Polish**: depois das histórias desejadas.

Ordem sugerida, em sequência e por arquivos compartilhados: Foundational → US1 → US2 → US3 → US4 →
US5 → Polish.

## Parallel Examples

- Foundational: T002, T003 e T004 juntos; depois T008 e T009 juntos.
- US2: T022, T023, T030 e T031 juntos (DTOs, validator, tipos e services do frontend). T028 e T029
  depois do T024.
- US3: T037 em paralelo com T042. T041 depois do T038.

## Implementation Strategy

1. **MVP**: Foundational e US1. O acesso compartilhado existe e é seguro (o filtro é por membro),
   mesmo sem convites.
2. Acrescentar a US2: o convite é a forma real de ganhar membros.
3. Acrescentar US3 e US4 juntas: suspensão do dono e exclusão removida. Assim ninguém fica sem
   saída.
4. Acrescentar a US5: gestão de membros.
5. Polish: constitution, documentação e validação com banco. Fazer PR próprio. O deploy é manual e
   só com confirmação.
