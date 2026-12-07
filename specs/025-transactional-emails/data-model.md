# Data Model: Emails transacionais

**Feature**: 025-transactional-emails | **Date**: 2026-12-06

## Tabela nova: `avabot_password_resets`

Link de recuperação de senha (US1, FR-003 a FR-005). Migração: `AddPasswordResets`.

| Coluna | Tipo | Regra |
|---|---|---|
| `password_reset_id` | `bigint` identity, PK `avabot_password_resets_pkey` | |
| `user_id` | `bigint` NOT NULL, FK `fk_user_password_reset` → `avabot_users.user_id` | `ClientSetNull` |
| `token_hash` | `varchar(64)` NOT NULL, índice **único** `ix_avabot_password_resets_token_hash` | SHA-256 em hex minúsculo. O token nunca é gravado. |
| `status` | `integer` NOT NULL, `DEFAULT 1` | `PasswordResetStatus`: 1 Pending, 2 Used, 3 Cancelled |
| `expires_at` | `timestamp without time zone` NOT NULL | `created_at` + 1 h |
| `used_at` | `timestamp without time zone` NULL | preenchido quando a senha é redefinida |
| `created_at` | `timestamp without time zone` NOT NULL | usado também no limite de 3 por hora |
| `updated_at` | `timestamp without time zone` NOT NULL | |

Índice `ix_avabot_password_resets_user_id_created_at` (`user_id`, `created_at`): serve para contar
os pedidos da última hora e para cancelar os pendentes.

### Entidade de domínio: `PasswordReset` (`AvaBot.Domain/Models/PasswordReset.cs`)

- `Prefix = "avabot_pwd_"`, `ExpectedLength = 54` (11 + 43), `ValidityHours = 1`,
  `MaxRequestsPerHour = 3`.
- `GenerateToken()`, `ComputeHash(token)` e `HasExpectedFormat(token)` seguem o mesmo padrão de
  `AgentInvite`.
- `IsUsableAt(now)` é verdadeiro quando `Status == Pending && ExpiresAt > now`.
- A navegação `User` aponta para o dono do link.

### Estados

```text
Pending ──(redefinição com o token)──▶ Used
Pending ──(novo pedido da mesma conta)──▶ Cancelled
Pending ──(passou de expires_at)──▶ (continua Pending no banco, mas IsUsableAt = false)
```

Os registros não são apagados nesta feature. O volume é de no máximo 3 por conta por hora. Uma
limpeza de registros antigos pode entrar depois, como o `PowerBIQueryLogCleanupService`.

### Repositório: `IPasswordResetRepository<PasswordReset>`

| Método | Uso |
|---|---|
| `AddAsync(PasswordReset)` | novo link |
| `GetByTokenHashAsync(string hash)` | redefinição (com `Include(User)`) |
| `CountCreatedSinceAsync(long userId, DateTime since)` | limite de 3 por hora |
| `CancelPendingAsync(long userId, DateTime now)` | invalida os anteriores antes de criar o novo |
| `UpdateAsync(PasswordReset)` | marca como usado |

## Nenhuma mudança nas tabelas existentes

- `avabot_users`: a senha nova é gravada pelo mesmo `PasswordHash` (PBKDF2). Não existe coluna de
  "email confirmado" (decisão "só avisos").
- `avabot_agent_invites`: o fluxo não muda. O email é enviado com o token já gerado ou recuperado
  da cópia cifrada.
- `avabot_agent_members` e `avabot_agents`: só são lidos, para saber os destinatários.

## Objetos sem persistência

### `EmailTemplate` (enum em `AvaBot.Application/Services/Email/EmailTemplate.cs`)

Cada valor corresponde a uma pasta em `EmailTemplates/`. A tabela "Campos" é a fonte que o teste de
contrato confere contra os arquivos.

| Valor | Pasta | Campos (além de `appName`, `appUrl` e `year`, que entram sempre) |
|---|---|---|
| `Welcome` | `welcome` | `userName`, `panelUrl` |
| `PasswordReset` | `password-reset` | `userName`, `resetUrl`, `validityMinutes` |
| `PasswordChanged` | `password-changed` | `userName`, `changedAt`, `forgotUrl` |
| `AgentInvite` | `agent-invite` | `agentName`, `inviterName`, `acceptUrl`, `expiresAt` |
| `InviteAccepted` | `invite-accepted` | `inviterName`, `memberName`, `memberEmail`, `agentName`, `membersUrl` |
| `AgentSuspended` | `agent-suspended` | `userName`, `agentName`, `actorName`, `changedAt`, `settingsUrl` |
| `AgentReactivated` | `agent-reactivated` | `userName`, `agentName`, `actorName`, `changedAt`, `settingsUrl` |
| `MemberRemoved` | `member-removed` | `userName`, `agentName`, `actorName` |
| `MemberLeft` | `member-left` | `ownerName`, `memberName`, `memberEmail`, `agentName`, `membersUrl` |

As datas são formatadas em pt-BR, no fuso `America/Sao_Paulo`, como `06/12/2026 às 14:30`. Esse
fuso vira a constante `EmailFormatting.TimeZoneId`.

### `EmailMessage` (item da fila)

| Campo | Tipo | Observação |
|---|---|---|
| `Template` | `EmailTemplate` | |
| `ToEmail` / `ToName` | `string` | um destinatário por mensagem (FR-017) |
| `Fields` | `IReadOnlyDictionary<string, string>` | valores crus; quem codifica é o renderizador |
| `UserId` | `long?` | só para o log |

### `EmailSendOutcome` (resultado do envio síncrono do convite)

`Sent`, `Disabled` ou `Failed`. A API expõe esse valor como `emailStatus` (`"sent"`, `"disabled"`,
`"failed"`), descrito em [contracts/api.md](contracts/api.md).

## Validações

| Regra | Onde |
|---|---|
| Email do pedido de recuperação: obrigatório, formato de email, até 260 caracteres | `ForgotPasswordInfoValidator` |
| Token da redefinição: obrigatório, e `HasExpectedFormat` é conferido no serviço | `ResetPasswordInfoValidator` + `UserService` |
| Senha nova: mínimo de 8 e máximo de 128 caracteres, como no cadastro | `ResetPasswordInfoValidator` |
| Conta inativa (`Status != 1`): nem token nem email | `UserService.RequestPasswordResetAsync` |
