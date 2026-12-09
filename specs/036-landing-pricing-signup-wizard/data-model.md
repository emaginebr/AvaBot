# Data Model: feature 036

Migração `AddEmailVerification`.

## `avabot_users` (alterada)

| Coluna | Tipo | Regra |
|---|---|---|
| `email_verified_at` | `timestamptz null` | nula = e-mail não confirmado. A migração faz `update avabot_users set email_verified_at = created_at` |

`User.IsEmailVerified => EmailVerifiedAt != null`.

## `avabot_email_verification_codes` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `email_verification_code_id` | `bigint` identity PK | |
| `user_id` | `bigint` FK → `avabot_users` (cascade) | |
| `email` | `varchar(260)` | e-mail para o qual o código foi enviado. A confirmação só vale se ainda for o e-mail da conta |
| `code_hash` | `varchar(64)` | SHA-256 hex de `"{userId}:{code}"`. O código nunca é gravado |
| `expires_at` | `timestamptz` | envio + 15 min |
| `attempts` | `int` default 0 | tentativas erradas; na 5ª o código é invalidado |
| `created_at` | `timestamptz` | data do envio, usada nos limites de 60 s e 5 por hora |
| `used_at` | `timestamptz null` | data da confirmação |
| `invalidated_at` | `timestamptz null` | quando um envio novo, a troca de e-mail ou a 5ª tentativa invalida o código |

Índice: `ix_email_verification_codes_user_created` em `(user_id, created_at desc)`.

### Estados do código

```text
vigente ──(código certo)──▶ usado
   │
   ├──(5ª tentativa errada)──▶ invalidado
   ├──(novo envio / troca de e-mail)──▶ invalidado
   └──(passou de expires_at)──▶ vencido (calculado, sem gravação)
```

Código vigente = o último do usuário com `used_at` e `invalidated_at` nulos e `expires_at` no futuro.

## Regras

- **Envio**:
  - exige a conta pendente;
  - exige 60 s desde o `created_at` do último código;
  - permite no máximo 5 envios nos últimos 60 min, senão 429 com "Muitos envios. Tente de novo em
    alguns minutos.";
  - invalida o código anterior.
- **Confirmação**:
  - código vigente e certo: grava `used_at` e `users.email_verified_at = now` e enfileira as boas-vindas;
  - código errado: `attempts++`; na 5ª tentativa, invalida o código;
  - sem código vigente: "Código inválido ou vencido.".
- **Troca de e-mail**:
  - só com a conta pendente;
  - o e-mail novo não pode existir em outra conta (409);
  - a troca grava `users.email`, invalida o código e envia outro, respeitando os limites de envio.
- **Plano lembrado**: fica só no navegador (`localStorage` `avabot.signupPlan`). Nada no banco.
