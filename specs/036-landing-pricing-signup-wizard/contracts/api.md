# API Contract: feature 036

Todas as respostas usam o envelope atual `{ sucesso, mensagem, dados }`.

## Mudanças em endpoints existentes

### `POST auth/register` (anônimo)

- Cria a conta com `email_verified_at` nulo e envia o código. Não envia mais o e-mail de boas-vindas.
- **201**: `AuthResultInfo` como hoje (token e usuário), com `user.emailVerified = false`.
- **409**: "Este e-mail já tem conta." Mesma mensagem de hoje.

### `POST auth/login` (anônimo)

Não muda. `user.emailVerified` indica se o frontend leva o usuário à confirmação.

### `GET auth/me`, `PUT auth/me` (policy `PendingEmail`)

Aceitam a conta pendente. `UserInfo` ganha `emailVerified: boolean`.

### Policy padrão (`[Authorize]` de todos os controllers do painel)

A conta pendente recebe:

```json
HTTP 403
{ "sucesso": false, "mensagem": "Confirme seu e-mail para continuar.", "codigo": "email_not_verified" }
```

## Endpoints novos (policy `PendingEmail`)

### `POST auth/email-verification/confirm`

```json
{ "code": "123456" }
```

| Status | Quando | Corpo |
|---|---|---|
| 200 | código certo, ou a conta já estava confirmada | `UserInfo` com `emailVerified: true`, mensagem "E-mail confirmado" |
| 400 | formato inválido (não tem 6 dígitos) | mensagem de validação |
| 400 | código errado, vencido ou invalidado | "Código inválido ou vencido." e `dados: { attemptsLeft, requiresNewCode }` |

### `POST auth/email-verification/resend`

Sem corpo.

| Status | Quando | Corpo |
|---|---|---|
| 200 | código enviado | `{ resendAvailableAt, expiresAt }` |
| 409 | a conta já está confirmada | "Seu e-mail já está confirmado." |
| 429 | menos de 60 s desde o último envio, ou mais de 5 envios por hora | "Aguarde para reenviar o código." ou "Muitos envios. Tente de novo em alguns minutos.", com `dados.resendAvailableAt` |

### `PUT auth/email-verification/email`

```json
{ "email": "novo@exemplo.com" }
```

| Status | Quando | Corpo |
|---|---|---|
| 200 | e-mail trocado e código enviado | `UserInfo` (com o e-mail novo) e `{ resendAvailableAt, expiresAt }` |
| 400 | e-mail inválido | validação |
| 409 | e-mail em outra conta | "Este e-mail já tem conta." |
| 409 | a conta já está confirmada | "Seu e-mail já está confirmado." |
| 429 | limites de envio | igual ao resend |

### `GET auth/email-verification`

Situação, usada pela tela ao recarregar:

```json
{ "email": "a@b.com", "emailVerified": false, "resendAvailableAt": "…", "expiresAt": "…" }
```

## Sem mudança

- `GET plans` (anônimo): continua sendo a fonte dos preços da página principal e do wizard.
- `POST agents`: o wizard o chama sem `planKey`, e o agente nasce no Gratuito.
- Checkout (`/payments/*`): nada muda.

## Segurança

- O código nunca aparece em resposta nem em log. O log registra só `userId` e o evento (enviado,
  confirmado, tentativa errada).
- `confirm` e `resend` também têm limite por usuário (R2), e não só por IP.
