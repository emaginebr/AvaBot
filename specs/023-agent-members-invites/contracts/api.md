# Contrato: API REST (painel)

Envelope atual `Result<T>` (`sucesso`, `mensagem`, `dados`). Autenticação JWT do painel, salvo
quando indicado. "Membro" significa usuário em `avabot_agent_members`. Agente de que o usuário não é
membro responde **404**, como hoje.

## Agentes (alterados)

| Método | Rota | Quem | Mudança |
|---|---|---|---|
| GET | `/agents` | usuário | lista os agentes **de que é membro** |
| GET | `/agents/{id}` | membro | antes só o dono |
| PUT | `/agents/{id}` | membro | antes só o dono |
| ~~DELETE~~ | ~~`/agents/{id}`~~ | — | **removido** (a rota deixa de existir e responde 404/405) |
| ~~PATCH~~ | ~~`/agents/{id}/status`~~ | — | substituído pelas duas rotas abaixo |
| POST | `/agents/{id}/suspend` | **dono** | `status = 0`, idempotente; um membro não dono recebe **403** "Só o dono do agente pode suspendê-lo" |
| POST | `/agents/{id}/reactivate` | **dono** | `status = 1`, idempotente; um membro não dono recebe **403** |

As demais rotas por agente (arquivos, sessões, Telegram, WhatsApp, Power BI, teste) passam de "dono"
para "membro" sem mudar a forma.

`AgentInfo` ganha dois campos:

```json
{ "isOwner": true, "ownerName": "Rodrigo" }
```

## Membros (novos)

| Método | Rota | Quem | Resposta |
|---|---|---|---|
| GET | `/agents/{id}/members` | membro | `AgentMemberInfo[]` |
| DELETE | `/agents/{id}/members/{userId}` | **dono** | 200. Tentar remover o dono: 400 "O dono não pode ser removido". Chamador que não é o dono: 403 |
| DELETE | `/agents/{id}/members/me` | membro que não é o dono | 200. O dono recebe 400 "O dono não pode sair do agente" |

```json
// AgentMemberInfo
{ "userId": 7, "name": "Ana", "email": "ana@x.com", "isOwner": false, "joinedAt": "2026-12-06T12:00:00Z" }
```

## Convites (novos)

| Método | Rota | Auth | Quem | Resposta |
|---|---|---|---|---|
| GET | `/agents/{id}/invites` | JWT | membro | `AgentInviteInfo[]` pendentes e no prazo |
| POST | `/agents/{id}/invites` | JWT | membro | body `{ "email": "..." }` → `AgentInviteInfo` (201 se novo, 200 se renovou o pendente). 400 "Esta pessoa já tem acesso ao agente" |
| DELETE | `/agents/{id}/invites/{inviteId}` | JWT | membro | cancela; 404 se não estiver pendente |
| GET | `/invites/{token}` | **anônimo** | — | `InvitePreviewInfo`; qualquer convite inválido → 404 "Convite inválido ou expirado" (mesma resposta sempre) |
| POST | `/invites/{token}/accept` | JWT | conta do email convidado | `AgentInfo` do agente. Inválido → 404 (mesma mensagem). Email diferente → 403 "Este convite foi enviado para outro email" |

```json
// AgentInviteInfo
{ "agentInviteId": 3, "email": "ana@x.com", "invitedByName": "Rodrigo",
  "expiresAt": "2026-12-13T12:00:00Z", "token": "avabot_inv_..." }

// InvitePreviewInfo
{ "agentName": "AvaBot Vendas", "invitedByName": "Rodrigo", "email": "ana@x.com", "expiresAt": "..." }
```

`token` só vai para membros do agente, porque permite recopiar o link. O link é
`{origin}/convite/{token}`.

O `GET /invites/{token}` anônimo devolve o email convidado para pré-preencher o cadastro. Quem tem
o link já sabe para quem ele foi feito, então não há vazamento além do próprio link.

## MCP (alterado)

- Todas as ferramentas passam a enxergar os agentes de que o dono da chave é **membro**.
- `definir_agente_ativo(agentId, active)`: mesma assinatura. Se o chamador não for o dono, retorna
  erro de ferramenta "Só o dono do agente pode suspendê-lo". Descrição nova: "Suspende (active =
  false) ou reativa (active = true) um agente. Só o dono pode. Agentes não são excluídos."
- `McpServerInstructions`: a regra (1) passa a dizer "agentes não são excluídos; o dono pode
  suspender".
- Nenhuma ferramenta de convite ou membros (fora do escopo, spec Assumptions).
