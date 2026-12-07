# Contrato da API: emails transacionais

Todas as respostas usam o envelope atual, `Result<T>` (`sucesso`, `mensagem`, `dados`, `erros`).
Os caminhos são relativos à API: `/api` em produção e em homologação.

## `POST auth/password/forgot` (novo, `[AllowAnonymous]`)

Pede o link de recuperação de senha (US1).

**Request**

```json
{ "email": "pessoa@exemplo.com" }
```

**Responses**

| Status | Quando | Corpo |
|---|---|---|
| `200` | **sempre** que o email é válido: conta existente, inexistente, inativa ou acima do limite | `sucesso: true`, `mensagem: "Se houver uma conta com este email, enviamos as instruções para redefinir a senha."`, `dados: null` |
| `400` | email vazio, inválido ou com mais de 260 caracteres | `sucesso: false`, `erros: [...]` |
| `500` | erro inesperado do banco | `sucesso: false`, `mensagem: "Erro ao solicitar a recuperação de senha"` |

Regras:
- A resposta e o tempo de resposta não dependem de a conta existir. O email entra na fila e sai em
  segundo plano (R3).
- O email é normalizado com `User.NormalizeEmail`.
- Com 3 links criados na última hora para a conta, não se cria outro, e a resposta é a mesma.

## `POST auth/password/reset` (novo, `[AllowAnonymous]`)

Define a senha nova com o token do link.

**Request**

```json
{ "token": "avabot_pwd_…", "newPassword": "nova-senha-123" }
```

**Responses**

| Status | Quando | Corpo |
|---|---|---|
| `200` | token válido, pendente e no prazo | `sucesso: true`, `mensagem: "Senha redefinida. Entre com a senha nova."`, `dados: null` |
| `400` | validação: token vazio, senha com menos de 8 ou mais de 128 caracteres | `sucesso: false`, `erros: [...]` |
| `400` | token com formato errado, inexistente, usado, cancelado, vencido ou de conta inativa | `sucesso: false`, `mensagem: "Link inválido ou expirado. Peça um novo."` |
| `500` | erro inesperado | `sucesso: false`, `mensagem: "Erro ao redefinir a senha"` |

Efeitos de um sucesso:
- grava a senha nova com PBKDF2;
- marca o link como `Used`;
- libera o bloqueio de login do email (as chaves `login-fail` e `login-lock` do cache);
- põe na fila o email `PasswordChanged`.

A resposta **não** traz token de login: a pessoa entra pela tela de login.

## `PUT auth/me/password` (existente: muda só o efeito)

Depois de um sucesso, põe na fila o email `PasswordChanged`. O contrato HTTP não muda.

## `POST auth/register` (existente: muda só o efeito)

Depois de criar a conta, põe na fila o email `Welcome`. O contrato HTTP não muda. A conta criada pelo
`UserBootstrapService` (o administrador inicial) não recebe email.

## `POST agents/{id}/invites` (existente: resposta ampliada)

`AgentInviteInfo` ganha um campo:

```json
{
  "agentInviteId": 12,
  "email": "b@exemplo.com",
  "invitedByName": "Ana",
  "expiresAt": "2026-12-13T14:30:00Z",
  "token": "avabot_inv_…",
  "emailStatus": "sent"
}
```

| `emailStatus` | Significado | Mensagem da resposta |
|---|---|---|
| `"sent"` | a MailerSend aceitou o email (202) | criado: `"Convite criado e enviado por email para b@exemplo.com"`; renovado: `"Já havia um convite pendente: a validade foi renovada e o email foi reenviado"` |
| `"failed"` | o envio falhou (erro do provedor, timeout ou destinatário suprimido) | `"Convite criado, mas o email não pôde ser enviado. Copie o link e envie para a pessoa"`. Na renovação, a mesma frase começa com "Validade renovada". |
| `"disabled"` | envio de email desligado no ambiente | a mesma mensagem de `"failed"` |

- O status HTTP continua o mesmo: `201` quando cria e `200` quando renova.
- Uma falha no email nunca muda o status HTTP nem desfaz o convite (FR-007).
- O envio do convite é **síncrono** e tem um prazo de 10 s (`MailerSend:TimeoutSeconds`).
- `GET agents/{id}/invites` devolve `emailStatus: null`, porque o campo só vem na criação e na
  renovação.

## Efeitos sem mudança de contrato HTTP

| Endpoint / ferramenta MCP | Email posto na fila |
|---|---|
| `POST invites/{token}/accept` | `InviteAccepted`, para quem convidou, se a conta estiver ativa |
| `POST agents/{id}/suspend` · `POST agents/{id}/reactivate` · MCP `definir_agente_ativo` | `AgentSuspended` ou `AgentReactivated`, para **cada** membro, inclusive o dono. Só quando o status muda de fato: uma chamada idempotente não envia nada. |
| `DELETE agents/{id}/members/{userId}` | `MemberRemoved`, para o membro removido |
| `DELETE agents/{id}/members/me` (sair) | `MemberLeft`, para o dono |


## Frontend: rotas novas

| Rota | Página | Comportamento |
|---|---|---|
| `/esqueci-senha` | `ForgotPasswordPage` | Formulário de email. Depois do envio, mostra sempre a mesma mensagem neutra e o link "Voltar para o login". |
| `/redefinir-senha` | `ResetPasswordPage` | Lê o token de `location.hash` e o tira da barra de endereço (`history.replaceState`). Pede a senha nova e a confirmação. Se der certo, vai para `/login` com toast de sucesso. Se o link for inválido, mostra a mensagem e o link "Pedir outro link" para `/esqueci-senha`. |

- `LoginPage`: sai "Esqueceu a senha? Fale com o suporte." e entra o link "Esqueci minha senha"
  para `/esqueci-senha` (SC-007).
- `AgentMembersPage`: o toast da criação de convite usa `emailStatus`:
  - `sent` → toast de sucesso;
  - `failed` ou `disabled` → toast de aviso, e o link continua visível para copiar.
