# Research: Agentes compartilhados, convites e suspensão

## R1. Onde mora a regra de acesso

**Decision**: Trocar o filtro `a.OwnerUserId == userId` por "é membro" nos três métodos do
`AgentRepository` que recebem o usuário:
- `GetAllByOwnerAsync` → `GetAllByMemberAsync`;
- `GetByIdAsync(id, userId)`;
- `GetBySlugAsync(slug, userId)`.

O filtro novo é `a.Members.Any(m => m.UserId == userId)`. Os parâmetros `ownerUserId` dos services
passam a se chamar `userId` (renome mecânico).

**Rationale**: Os services de agente, documentos, Power BI, sessões, Telegram e WhatsApp, além do
`McpCaller`, já validam o acesso só por esses métodos do repositório (levantamento: 105 usos de
`ownerUserId`, todos repassados até eles). Mudar o predicado num lugar só já entrega a FR-002 ao
painel e ao MCP de uma vez.

**Alternatives considered**: Checagem explícita em cada service: espalha a regra e arrisca esquecer
algum ponto. Uma policy de autorização no ASP.NET: o MCP e o painel passam o usuário aos services
de forma explícita, e uma policy não alcançaria as ferramentas MCP.

## R2. Modelo de membros

**Decision**: Criar a tabela `avabot_agent_members`, com as colunas:
- `agent_id` e `user_id` (PK composta);
- `invited_by_user_id` (opcional);
- `created_at`.

A coluna `avabot_agents.owner_user_id` continua e marca o dono. Toda escrita que muda o dono, hoje
só a criação e o bootstrap de órfãos, também insere o membro.

**Rationale**: O dono é único e é um atributo do agente. "Membro" é N:N. Manter `owner_user_id`
evita mudar as features 016/017 além do necessário e dá suporte à regra "dono sempre é membro".

**Alternatives considered**: Coluna `role` na tabela de membros, sem `owner_user_id`: exigiria
garantir "exatamente um owner" por trigger ou código, sem ganho, já que a spec não tem níveis.

## R3. Migração dos dados existentes

**Decision**: A migração `AddAgentMembersAndInvites` cria as tabelas e roda o SQL abaixo:

```sql
INSERT INTO avabot_agent_members (agent_id, user_id, created_at)
SELECT agent_id, owner_user_id, (now() at time zone 'utc') FROM avabot_agents WHERE owner_user_id IS NOT NULL
```

O `AssignOwnerToOrphansAsync` do `UserBootstrapService` passa a inserir também os membros dos
órfãos.

**Rationale**: Cumpre a FR-005 e o SC-006 sem passo manual em produção.

## R4. Código do convite

**Decision**: O token tem a forma `avabot_inv_` + 32 bytes aleatórios em base64url, gerado como em
`McpAccessKey.GenerateKey`. A tabela guarda:
- `token_hash` (SHA-256 hex, índice único), usado para localizar o convite pelo link;
- `token_encrypted` (`ISecretProtector`, AES-GCM, já usado nas credenciais), usado para mostrar o
  link de novo enquanto o convite estiver pendente.

No aceite, o cancelamento ou a expiração detectada, `token_encrypted` vira `null`.

**Rationale**: A FR-011 pede o código ilegível no banco e o link copiável de novo. Só o hash não
permite recopiar o link. Só a cópia cifrada exigiria decifrar todos os convites para achar um.

**Alternatives considered**: Gerar um código novo a cada "copiar": invalidaria links já enviados.

## R5. Expiração e estados

**Decision**: `status`: 1 pendente, 2 aceito, 3 cancelado. "Expirado" não é gravado: é derivado de
`status = 1 AND expires_at < now()`, como nas outras validades do projeto. `expires_at` é
`created_at` mais 7 dias. Um convite pendente repetido para o mesmo agente e email renova
`expires_at` e devolve o mesmo link (FR-015). Há um índice único parcial em `(agent_id, email)
WHERE status = 1`.

**Rationale**: Dispensa job de limpeza. O índice parcial impede convites pendentes duplicados.

## R6. Aceite e redirecionamento

**Decision**: Duas rotas no frontend:
- `/convite/:token`, pública, mostra o resumo via `GET /invites/{token}` (anônimo; devolve agente e
  quem convidou só se o convite for válido);
- o aceite chama `POST /invites/{token}/accept` (autenticado), que confere o email normalizado da
  conta (`User.NormalizeEmail`).

`LoginPage` e `RegisterPage` aceitam `?redirect=/convite/<token>` e só seguem caminhos internos que
começam com `/`, sem `//`. Com o redirect presente, o cadastro já vem com o email do convite
preenchido.

**Rationale**: O resumo público ajuda quem ainda não tem conta (FR-013). As respostas de convite
inválido são idênticas (FR-014). Restringir o redirect a caminhos internos evita open redirect.

**Alternatives considered**: Aceite sem login, criando a conta no próprio convite: duplica o
cadastro da feature 016.

## R7. Suspensão

**Decision**: Reaproveitar `Agent.Status` (1 ativo, 0 suspenso). Não muda nada nos canais
(`SessionController`, `ChatWebSocketHandler`, `TelegramController`/`TelegramService`,
`WhatsappService` já barram `Status == 0`). Mudanças:
- `SetActiveAsync` e `ToggleStatusAsync` passam a exigir `agent.OwnerUserId == userId`. Senão
  lançam `AgentOwnerRequiredException` (nova, herda de `InvalidOperationException`) com "Só o dono do
  agente pode suspendê-lo". O controller responde 403. O MCP já mapeia `InvalidOperationException`
  para erro de ferramenta com a mensagem.
- O endpoint `PATCH /agents/{id}/status` dá lugar a `POST /agents/{id}/suspend` e
  `POST /agents/{id}/reactivate`, ambos idempotentes.
- A ferramenta MCP `definir_agente_ativo` mantém nome e assinatura, para não quebrar clientes
  configurados, e ganha a regra de dono e a descrição nova.
- Os rótulos no painel passam a ser "Suspenso" e "Suspender/Reativar".

**Rationale**: A FR-017 manda seguir o comportamento atual de agente inativo. Reusar o status não
exige migração de valores.

**Alternatives considered**: Uma coluna nova `suspended_at`: duplicaria o estado.

## R8. Remoção da exclusão

**Decision**: Remover `DELETE /agents/{id}`, `AgentService.DeleteAsync`, `IAgentRepository.DeleteAsync`
e `AgentRepository.DeleteAsync`. No frontend, remover `AgentService.delete`, o botão e o modal na
`AgentListPage` e na `AgentSettingsPage`. Ajustar `McpServerInstructions` e a descrição de
`definir_agente_ativo`, que citam "exclusão pelo painel". Remover os testes da exclusão.
`DeleteChunksByAgentIdAsync` só fica se tiver outro uso.

**Rationale**: FR-019 e FR-020. Remover o caminho em vez de escondê-lo garante o SC-005.

## R9. Remoção de membros e saída

**Decision**: A remoção e a saída apagam a linha de `avabot_agent_members`.
- `DELETE /agents/{id}/members/{userId}`: só o dono, e nunca o próprio dono.
- `DELETE /agents/{id}/members/me`: o próprio membro sai, desde que não seja o dono.

O acesso some na próxima requisição, porque não há cache de membros.

## R10. Exibição de papel na lista

**Decision**: `AgentInfo` ganha `isOwner` (bool) e `ownerName` (string). A lista de agentes e o
`AgentSelector` mostram um selo "Dono" ou "Compartilhado". `isOwner` controla a exibição de
Suspender/Reativar e de "Remover membro".
