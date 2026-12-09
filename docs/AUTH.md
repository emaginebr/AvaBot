# Autenticação e cadastro

> Contas de usuário do painel: cadastro, confirmação do e-mail por código de 6 dígitos, login, bloqueio
> do painel para contas pendentes e o wizard do primeiro agente (features 016, 025 e 036).

**Created:** 2026-12-09
**Last Updated:** 2026-12-09

---

## Visão geral

O painel usa **contas de usuário** guardadas no banco (`avabot_users`). Qualquer pessoa cria uma conta
em `/register` com nome, e-mail e senha (mínimo de 8 caracteres). O login emite um JWT (HS256) válido
por 30 dias. Depois de 5 logins errados para o mesmo e-mail, novas tentativas são recusadas por 15
minutos. Não há conta de administrador embutida.

Desde a feature 036, o cadastro tem **duas etapas**:

1. **Sua conta**: nome, e-mail e senha.
2. **Confirme seu e-mail**: um código de 6 dígitos enviado por e-mail.

O painel só abre depois da confirmação. Uma conta confirmada que ainda não tem agente cai no wizard
**"Crie seu agente"** (veja [Wizard do primeiro agente](#wizard-do-primeiro-agente)).

```mermaid
sequenceDiagram
    actor V as Visitante
    participant F as Frontend
    participant API
    participant M as MailerSend (fila)

    V->>F: /register (nome, e-mail, senha)
    F->>API: POST auth/register
    API->>M: código de 6 dígitos (modelo email-verification)
    API-->>F: 201 token + user (emailVerified = false)
    F->>V: /confirmar-email
    V->>F: digita o código
    F->>API: POST auth/email-verification/confirm
    API->>M: boas-vindas (modelo welcome, uma única vez)
    API-->>F: 200 UserInfo (emailVerified = true)
    F->>V: /admin (sem agente: /admin/comecar)
```

---

## Confirmação do e-mail

### Regras do código

| Regra | Valor |
|---|---|
| Formato | 6 dígitos (`RandomNumberGenerator`, com zeros à esquerda) |
| Validade | **15 minutos** a partir do envio |
| Tentativas | **5** tentativas erradas; na 5ª, o código é invalidado e só um código novo é aceito |
| Reenvio | só **60 s** depois do último envio |
| Limite de envios | no máximo **5 envios por hora** por conta |
| Código vigente | um só: o último enviado, não usado e não invalidado. Um envio novo invalida os anteriores |
| Uso | único: depois de confirmado, o código não vale mais |

- Um código errado, vencido ou invalidado responde "Código inválido ou vencido.", com as tentativas
  restantes (`attemptsLeft`) e `requiresNewCode` quando é preciso pedir outro.
- O código vale só para o e-mail para o qual foi enviado. Trocar o e-mail invalida o código.
- A comparação é em tempo constante (`CryptographicOperations.FixedTimeEquals`).

### Troca de e-mail

Antes de confirmar, a tela "Confirme seu e-mail" oferece **"Trocar e-mail"**: a conta passa a usar o
endereço novo, o código anterior é invalidado e um código novo é enviado, respeitando os limites de
envio. Um e-mail que já existe em outra conta responde 409 "Este e-mail já tem conta.". Uma conta já
confirmada não troca o e-mail por aqui.

### O que é guardado

- `avabot_users.email_verified_at` (`timestamptz`, nula = e-mail não confirmado). A conta está
  confirmada quando a coluna não é nula (`User.IsEmailVerified`).
- `avabot_email_verification_codes`: um registro por envio, com o e-mail de destino, a validade, as
  tentativas, a data do uso e a data da invalidação. **O código nunca é gravado**: fica só o hash
  SHA-256 de `"{userId}:{code}"` (`code_hash`).
- O código nunca aparece em resposta nem em log. O log registra só o `userId` e o evento (enviado,
  confirmado, tentativa errada).

A migração **`AddEmailVerification`** cria a coluna e a tabela (FK em cascade e índice
`(user_id, created_at desc)`) e preenche `email_verified_at = created_at` em todas as contas que já
existiam: **as contas antigas são tratadas como confirmadas** e entram no painel direto.

---

## Bloqueio do painel

Uma conta com o e-mail não confirmado **não acessa o painel nem a API do painel**. A policy padrão do
`[Authorize]` inclui o `EmailVerifiedRequirement`, e a conta pendente recebe:

```json
HTTP 403
{ "sucesso": false, "mensagem": "Confirme seu e-mail para continuar.", "codigo": "email_not_verified" }
```

- Só o resultado positivo fica em cache (60 s no `IMemoryCache`), para a liberação valer logo depois da
  confirmação, sem trocar o token.
- A conta pendente só pode usar a policy **`PendingEmail`**: `GET auth/me`, `PUT auth/me` (nome) e os
  endpoints de confirmação. Sair é só no cliente. O `PUT auth/me/password` continua exigindo o e-mail
  confirmado.
- No frontend, o `ProtectedRoute` leva a conta com `user.emailVerified === false` a
  `/confirmar-email?redirect=…`. Um 403 com `codigo: "email_not_verified"` em qualquer chamada faz o
  mesmo. O login de uma conta pendente também vai direto para a confirmação.
- A policy do MCP não muda: uma conta pendente não tem agente, então não tem token de agente.

---

## Endpoints

Todas as respostas usam o envelope `{ sucesso, mensagem, dados }`.

| Método | Rota | Acesso | Descrição |
|---|---|---|---|
| POST | `auth/register` | anônimo | Cria a conta com o e-mail não confirmado e envia o código. 201 com token e `user.emailVerified = false`; 409 "Este e-mail já tem conta." |
| POST | `auth/login` | anônimo | Sem mudança; `user.emailVerified` indica se o frontend leva à confirmação |
| GET / PUT | `auth/me` | `PendingEmail` | Conta atual / troca do nome; `UserInfo` ganhou `emailVerified` |
| GET | `auth/email-verification` | `PendingEmail` | Situação: `{ email, emailVerified, resendAvailableAt, expiresAt }` |
| POST | `auth/email-verification/confirm` | `PendingEmail` | `{ "code": "123456" }` → 200 `UserInfo` ("E-mail confirmado"); 400 formato inválido; 400 "Código inválido ou vencido." com `dados: { attemptsLeft, requiresNewCode }` |
| POST | `auth/email-verification/resend` | `PendingEmail` | Sem corpo → 200 `{ resendAvailableAt, expiresAt }`; 409 "Seu e-mail já está confirmado."; 429 "Aguarde para reenviar o código." ou "Muitos envios. Tente de novo em alguns minutos.", com `dados.resendAvailableAt` |
| PUT | `auth/email-verification/email` | `PendingEmail` | `{ "email": "novo@exemplo.com" }` → 200 `UserInfo` e `{ resendAvailableAt, expiresAt }`; 400 e-mail inválido; 409 e-mail em outra conta ou conta já confirmada; 429 limites de envio |

A confirmação de uma conta que já estava confirmada responde 200.

---

## E-mails

- O código sai pelo modelo **`email-verification`**, no layout dos e-mails transacionais (feature 025),
  com o código em destaque, a validade de 15 minutos e "Se não foi você, ignore este e-mail.".
- O **e-mail de boas-vindas** (`welcome`) não sai mais no cadastro: sai **só na confirmação**, uma
  única vez, na passagem de pendente para confirmado.
- Uma falha ao enviar o código não desfaz a conta: a tela permite reenviar.

Detalhes em [EMAILS.md](EMAILS.md).

---

## Telas

| Rota | Conteúdo |
|---|---|
| `/register` | "Etapa 1 de 2: Sua conta". Com `?plano`, mostra o selo "Plano escolhido: {Plano}". E-mail já cadastrado: "Este e-mail já tem conta." com o link "Entrar". |
| `/confirmar-email` | "Etapa 2 de 2: Confirme seu e-mail". "Enviamos um código de 6 dígitos para **{email}**.", 6 caixas (aceita colar, `autocomplete="one-time-code"`, envia sozinho ao completar), "Reenviar código" com contagem regressiva ("Reenviar em 0:42"), "Trocar e-mail" inline e "Sair". No sucesso, "E-mail confirmado!" e o `redirect` ou `/admin`. |

**Convites.** O cadastro aberto por um convite (`?redirect=/convite/{token}&email=…`) preserva o
`redirect` na confirmação. Depois de confirmar, a pessoa volta ao convite para aceitá-lo e, como passa
a ser membro, o wizard do primeiro agente não abre.

---

## Wizard do primeiro agente

Ao entrar no painel, uma conta confirmada **sem nenhum agente vinculado** (nem como dono, nem como
membro) é levada a `/admin/comecar`, o wizard **"Crie seu agente"**. O `AdminLayout` decide pela lista
de `GET /agents`: lista vazia redireciona ao wizard, exceto em `/admin/account`. Uma conta com agentes
que abre `/admin/comecar` volta a `/admin`.

As etapas (**Dados básicos → Selecionar plano → Pagamento**), o plano lembrado da página principal e o
pagamento com a origem `primeiro-agente` estão em
[PLANS.md](PLANS.md#página-principal-e-wizard-do-primeiro-agente).

---

## Referências

- Spec: [`specs/036-landing-pricing-signup-wizard/`](../specs/036-landing-pricing-signup-wizard/spec.md)
- Contrato da API: [`contracts/api.md`](../specs/036-landing-pricing-signup-wizard/contracts/api.md)
- E-mails transacionais: [EMAILS.md](EMAILS.md)
- Planos e pagamentos: [PLANS.md](PLANS.md), [PAYMENTS.md](PAYMENTS.md)
