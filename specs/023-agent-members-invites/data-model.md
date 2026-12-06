# Data Model: Agentes compartilhados, convites e suspensão

Migração única: `AddAgentMembersAndInvites`. Todas as FKs usam `ClientSetNull` (constitution:
nunca Cascade); timestamps sem timezone. Agentes não são excluídos (FR-019), então nada fica órfão
pelo lado do agente.

## `avabot_agents` (existente)

| Coluna | Mudança |
|---|---|
| `owner_user_id` | sem mudança de schema; passa a ser só "quem é o dono" (quem suspende e remove membros) |
| `status` | sem mudança; 1 = ativo, 0 = **suspenso** (só muda o rótulo) |

Entidade `Agent` ganha `ICollection<AgentMember> Members`.

## `avabot_agent_members` (nova) — `AgentMember`

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_id` | bigint, FK `fk_agent_member` → `avabot_agents` | PK composta (`avabot_agent_members_pkey`) |
| `user_id` | bigint, FK `fk_user_agent_member` → `avabot_users` | PK composta; índice próprio (lista "meus agentes") |
| `invited_by_user_id` | bigint null, FK → `avabot_users` | quem convidou; nulo para o dono e para a migração |
| `created_at` | timestamp without time zone | entrada no agente |

Invariantes:
- O dono (`avabot_agents.owner_user_id`) sempre tem linha aqui. A criação do agente, o bootstrap de
  órfãos e a migração garantem isso.
- O dono não pode ser removido, e o service garante essa regra.

Carga inicial (na migração):

```sql
INSERT INTO avabot_agent_members (agent_id, user_id, created_at)
SELECT agent_id, owner_user_id, (now() at time zone 'utc') FROM avabot_agents WHERE owner_user_id IS NOT NULL;
```

## `avabot_agent_invites` (nova) — `AgentInvite`

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_invite_id` | bigint identity | PK |
| `agent_id` | bigint, FK `fk_agent_invite` → `avabot_agents` | |
| `email` | varchar(260) | normalizado com `User.NormalizeEmail` |
| `invited_by_user_id` | bigint, FK → `avabot_users` | |
| `token_hash` | varchar(64) | SHA-256 hex do token; **índice único** |
| `token_encrypted` | varchar(512) null | token cifrado (`ISecretProtector`); vira null quando o convite deixa de estar pendente |
| `status` | int | 1 pendente, 2 aceito, 3 cancelado |
| `expires_at` | timestamp | `created_at` (ou renovação) + 7 dias |
| `accepted_by_user_id` | bigint null, FK → `avabot_users` | |
| `accepted_at` | timestamp null | |
| `created_at` / `updated_at` | timestamp | |

Índice único parcial: `(agent_id, email) WHERE status = 1`. Garante no máximo um convite pendente
por agente e email.

### Estados

```text
           criar (ou renovar se já houver pendente)
               │
               ▼
        ┌── Pendente ──┐────────── expires_at < now ──► Expirado (derivado, não gravado)
 aceitar│              │cancelar
        ▼              ▼
     Aceito        Cancelado
```

Regras de validação:
- Criar: o chamador precisa ser membro do agente e o email precisa ser válido. O email não pode ser de
  quem já é membro; nesse caso a resposta é "já tem acesso".
- Aceitar: o convite precisa estar pendente e no prazo. O usuário precisa estar ativo e ter
  `NormalizeEmail(user.Email) == invite.Email`. Se ele já for membro, o convite é marcado como aceito
  e nenhuma linha é inserida (idempotente).
- Cancelar: o convite precisa estar pendente e o chamador precisa ser membro do agente.

## Token

`avabot_inv_` + 32 bytes de `RandomNumberGenerator` em base64url (54 caracteres). O formato é
conferido antes de consultar o banco, como em `McpAccessKey.HasExpectedFormat`. O link é
`{origem do frontend}/convite/{token}`. O frontend monta o link com `window.location.origin` e a API
devolve só o token.
