# Emails transacionais

O AvaBot envia emails pela [MailerSend](https://www.mailersend.com), pela API REST v1 (feature 025).
São emails transacionais e **só de aviso**: nenhuma ação depende de um clique no email. As exceções
são a recuperação de senha, cujo link serve para definir a senha nova, e a confirmação do e-mail
(feature 036), cujo código de 6 dígitos é digitado na tela de cadastro.

## Os emails

| Email | Modelo | Quando sai | Quem recebe | Como sai |
|---|---|---|---|---|
| Confirmação de e-mail | `email-verification` | cadastro (`POST auth/register`), reenvio (`POST auth/email-verification/resend`) ou troca de e-mail antes de confirmar (`PUT auth/email-verification/email`) (feature 036) | o e-mail a confirmar | fila |
| Boas-vindas | `welcome` | e-mail confirmado pelo código (`POST auth/email-verification/confirm`), uma única vez. Desde a feature 036, não sai mais no cadastro | a pessoa | fila |
| Recuperação de senha | `password-reset` | "Esqueci minha senha" (`POST auth/password/forgot`) | o dono da conta, se ela existir e estiver ativa | fila |
| Senha alterada | `password-changed` | senha trocada na conta ou pelo link de recuperação | o dono da conta | fila |
| Convite | `agent-invite` | convite criado ou renovado (`POST agents/{id}/invites`) | o email convidado | **na hora** |
| Convite aceito | `invite-accepted` | convite aceito | quem convidou | fila |
| Agente suspenso | `agent-suspended` | o dono suspende o agente (painel ou MCP `definir_agente_ativo`) | cada membro, inclusive o dono | fila |
| Agente reativado | `agent-reactivated` | o dono reativa o agente | cada membro, inclusive o dono | fila |
| Membro removido | `member-removed` | o dono remove um membro | o membro removido | fila |
| Membro saiu | `member-left` | um membro sai do agente | o dono | fila |
| Troca de plano | `plan-changed` | upgrade ou troca para anual na confirmação do pagamento; renovação paga ("Renovação do plano"); cancelamento da assinatura ou troca para o Gratuito, na hora | só o dono do agente | fila |
| Compra de tokens | `tokens-purchased` | pagamento confirmado de um pacote de tokens (`POST agents/{id}/token-packs`), com a validade do lote | só o dono do agente | fila |
| Pagamento pendente | `payment-pending` | o Asaas gera a cobrança de renovação da assinatura no PIX ou no boleto | só o dono do agente | fila |
| Agente congelado | `payment-overdue` | plano pago vencido sem pagamento: o agente congela (feature 033); lembrete depois de 3 dias congelado | só o dono do agente | fila |
| Plano expirado | `plan-expired` | o agente volta para o Gratuito (fim da assinatura cancelada, cancelamento com a conta congelada ou fim do período sem assinatura) | só o dono do agente | fila |
| Assinatura necessária | `subscription-required` | agente antigo em plano pago sem assinatura, 7 dias antes de `plan_renews_at` | só o dono do agente | fila |

Regras comuns:

- **Um destinatário por email.** Num aviso para vários membros, cada um recebe o seu e ninguém vê
  o endereço dos outros.
- **Contas inativas não recebem nada.**
- **Uma falha no email nunca desfaz a ação.** O cadastro, a suspensão, a troca de senha e o
  convite valem do mesmo jeito. No convite, o painel avisa e o link continua disponível para copiar
  (`emailStatus`: `sent`, `failed` ou `disabled`).
- Suspender ou reativar um agente que já está no estado pedido não envia nada.

## Troca de plano e compra de tokens

Features 031, 032 e 033. Os dois emails são o comprovante da ação e vão **só para o dono** do agente,
nunca para os outros membros. Hoje só o dono troca o plano e compra tokens, então o destinatário é
quem fez a ação. Uma falha no email não desfaz a troca nem a compra: fica só o registro no log.

Desde a feature 032, numa compra paga os dois saem **só na confirmação do pagamento** (webhook ou
conciliação; no cartão aprovado, na hora), nunca ao gerar a cobrança.

O campo **`paymentNote`** substitui a antiga frase fixa "Nenhuma cobrança foi feita. A cobrança será
ativada em breve, e você será avisado antes.". As frases vêm de `PaymentNotes`
(`backend/AvaBot.Application/Services/Email/PaymentNotes.cs`), com data e hora de Brasília:

| Situação | `paymentNote` |
|---|---|
| PIX confirmado | "Pagamento confirmado por PIX em 08/12/2026 15:30." |
| Boleto compensado | "Pagamento confirmado por boleto em 08/12/2026 15:30." |
| Cartão aprovado | "Pagamento confirmado no cartão VISA final 1234 em 08/12/2026 15:30." (sem bandeira ou final, só "no cartão") |
| Forma desconhecida | "Pagamento confirmado em 08/12/2026 15:30." |
| Cancelamento da assinatura (ou troca para o Gratuito com assinatura) | "Assinatura cancelada. O plano Business continua até 08/01/2027; depois o agente passa para o Gratuito. Nenhuma nova cobrança será feita." |
| Sem cobrança (troca para o Gratuito sem assinatura) | "Nenhuma cobrança foi feita." |

O downgrade para outro plano pago é agendado para a renovação e não envia email ao ser agendado.

Os dois trazem também o botão "Ver o plano" (`/admin/plan`) e o link "Histórico de compras"
(`/admin/purchases`). Veja o histórico em [PLANS.md](PLANS.md#histórico-de-compras) e os pagamentos em
[PAYMENTS.md](PAYMENTS.md).

### `plan-changed`

Sai a cada troca de plano feita pelo dono e a cada renovação paga:
- **upgrade**: plano de ordem maior (por exemplo, Basic → Business), na confirmação do pagamento;
- **downgrade**: plano de ordem menor; com assinatura, é o aviso do cancelamento (para o Gratuito);
- **troca de ciclo**: mesmo plano, outro ciclo (mensal ↔ anual);
- **renovação** (feature 032): cada renovação paga da assinatura, com `changeLabel` "Renovação do
  plano". Se a renovação aplicou um downgrade agendado, `fromPlan` e `toPlan` mostram a troca.

Não sai email na criação do agente (vale o de boas-vindas da conta, enviado na confirmação do e-mail), nem numa "troca" para
o mesmo plano e ciclo, que não acontece.

| Campo | Exemplo |
|---|---|
| assunto | `{{changeLabel}}: {{agentName}} agora está no plano {{toPlan}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `changeLabel` | Upgrade de plano / Downgrade de plano / Troca de ciclo / Renovação do plano |
| `fromPlan` / `toPlan` | Basic / Business |
| `cycleLabel` | mensal / anual (20% de desconto) |
| `amountLabel` | R$ 399,00 por mês / R$ 3.830,40 por ano / Gratuito |
| `featuresSummary` | "Recursos liberados: WhatsApp e MCP." / "Recursos desligados: Telegram. As configurações continuam guardadas e voltam se você mudar de plano de novo." / "Os recursos do plano não mudam." |
| `actorName`, `changedAt` | Rodrigo, 08/12/2026 10:00 |
| `paymentNote` | Pagamento confirmado por PIX em 08/12/2026 15:30. |
| `periodNote` (feature 033) | "O plano vence em 07/01/2027. Os tokens do plano são válidos até 07/01/2027." / "O plano vence em 07/01/2027." (plano sem tokens) / "O plano Gratuito não tem vencimento." |
| `planUrl`, `purchasesUrl` | `{App:PublicUrl}/admin/plan`, `{App:PublicUrl}/admin/purchases` |

O tipo da troca e a frase dos recursos chegam prontos ao modelo, porque o renderizador não tem
condicionais. Com ganhos e perdas ao mesmo tempo, `featuresSummary` traz as duas frases.

### `tokens-purchased`

Sai a cada pacote de tokens pago, na confirmação do pagamento; duas compras seguidas geram dois
emails. Um PIX ou boleto que expira ou é cancelado não gera email. Desde a feature 033, o corpo diz
que os tokens comprados valem 30 dias a partir da confirmação e mostra o saldo disponível (soma dos
lotes ativos), não mais o saldo avulso.

| Campo | Exemplo |
|---|---|
| assunto | `Tokens adicionados ao agente {{agentName}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `tokensLabel` | 5.000.000 tokens |
| `validUntil` (feature 033) | 07/01/2027 15:30 (confirmação + 30 dias) |
| `balanceLabel` (feature 033, substitui `extraBalanceLabel`) | 6.000.000 tokens (saldo disponível depois da compra) |
| `actorName`, `purchasedAt` | Rodrigo, 08/12/2026 10:00 |
| `paymentNote` | Pagamento confirmado por PIX em 08/12/2026 15:30. |
| `planUrl`, `purchasesUrl` | `{App:PublicUrl}/admin/plan`, `{App:PublicUrl}/admin/purchases` |

## Pagamentos e assinatura

Feature 032. Quatro emails acompanham a assinatura recorrente dos planos. Todos vão **só para o dono**
do agente, saem pela fila e nunca desfazem a ação. Os links levam sempre à página de plano do painel
(`/admin/plan`), **nunca a uma página do Asaas**: o QR Code do PIX e a linha digitável do boleto
aparecem no painel. O Asaas não envia avisos próprios ao pagador (`notificationDisabled`). Regras de
assinatura e atraso em [PAYMENTS.md](PAYMENTS.md#assinatura-dos-planos).

Datas em `dd/MM/yyyy` (Brasília) e valores como no `amountLabel` do `plan-changed` ("R$ 399,00 por
mês" / "R$ 3.830,40 por ano"). Todos os links são `{App:PublicUrl}/admin/plan`.

### `payment-pending`

Sai quando o Asaas gera a cobrança de uma renovação no **PIX ou no boleto** (aviso `PAYMENT_CREATED`
ou rotina diária). Renovações no cartão não enviam este email, porque o Asaas cobra sozinho.

| Campo | Exemplo |
|---|---|
| assunto | `Pagamento da renovação do agente {{agentName}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `planName` | Business |
| `amountLabel` | R$ 399,00 por mês |
| `methodLabel` | PIX / boleto |
| `dueDate` | 08/01/2027 |
| `expiresOn` (feature 033) | 08/01/2027 ("O período atual do plano vence em {{expiresOn}}. Sem o pagamento até essa data, o agente fica congelado até a confirmação.") |
| `planUrl` | `{App:PublicUrl}/admin/plan` ("Pagar no painel") |

### `payment-overdue` (agente congelado)

Reescrito na feature 033. Avisa que o plano pago venceu sem pagamento e que o agente está
**congelado**: não responde no site, no widget, no Telegram, no WhatsApp nem no MCP. Diz também que o
painel continua aberto, que a configuração, a base de conhecimento, as integrações e os tokens
comprados ficam guardados, e que o agente volta com um novo período de 30 dias assim que o pagamento
for confirmado. Não fala mais em prazo de tolerância nem em volta ao Gratuito.

Sai ao congelar (aviso `PAYMENT_OVERDUE`, conciliação da compra pendente ou rotina diária, se o aviso
ainda não saiu) e, como lembrete, depois de 3 dias congelado (`OverdueSecondNoticeDays`, rotina
diária). Cada aviso sai uma única vez, controlado por `overdue_notices` na assinatura.

| Campo | Exemplo |
|---|---|
| assunto | `Agente congelado: o plano do agente {{agentName}} venceu` |
| `userName`, `agentName` | Rodrigo, Ava |
| `planName` | Business |
| `amountLabel` | R$ 399,00 por mês |
| `expiresOn` | 08/01/2027 (vencimento do período, em Brasília) |
| `planUrl` | `{App:PublicUrl}/admin/plan` ("Pagar agora") |

Os campos `overdueSince` e `graceEndsAt` saíram do modelo.

### `plan-expired`

Sai quando o agente passa para o Gratuito, com as configurações guardadas: pela rotina diária ou, com
a conta congelada, na hora do cancelamento. Desde a feature 033, o atraso não leva mais ao Gratuito e
não gera este email.

| Campo | Exemplo |
|---|---|
| assunto | `O agente {{agentName}} voltou ao plano Gratuito` |
| `userName`, `agentName` | Rodrigo, Ava |
| `fromPlan` | Business |
| `reasonLabel` | uma das frases abaixo |
| `planUrl` | `{App:PublicUrl}/admin/plan` ("Assinar um plano") |

| Motivo | `reasonLabel` |
|---|---|
| Fim do período de uma assinatura cancelada (inclusive por estorno) ou cancelamento com a conta congelada | "A assinatura foi cancelada e o período já pago terminou." |
| Fim do período de um agente sem assinatura | "O período do plano terminou sem uma assinatura ativa." |

### `subscription-required`

Sai para os agentes em plano pago sem assinatura (trocas anteriores à feature 032), quando faltam
exatamente 7 dias para `plan_renews_at` (`SubscriptionInviteDays`, rotina diária). Pode sair repetido
no mesmo dia se a API reiniciar depois das 06:00 UTC ou tiver mais de uma réplica (veja
[PAYMENTS.md](PAYMENTS.md#limitações-conhecidas)).

| Campo | Exemplo |
|---|---|
| assunto | `Assine para manter o plano do agente {{agentName}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `planName` | Business |
| `renewsAt` | 08/01/2027 (fim do período, em Brasília) |
| `planUrl` | `{App:PublicUrl}/admin/plan` ("Assinar") |

## Confirmação de e-mail

Feature 036. O cadastro cria a conta com o e-mail **não confirmado** e envia um código de 6 dígitos
pelo modelo `email-verification`. As regras (validade de 15 minutos, 5 tentativas, reenvio depois de
60 s com no máximo 5 envios por hora, troca de e-mail e bloqueio do painel) estão em
[AUTH.md](AUTH.md#confirmação-do-e-mail).

| Campo | Exemplo |
|---|---|
| assunto | `Seu código de confirmação do AvaBot` |
| `userName` | Rodrigo |
| `code` | 042917 (em destaque) |
| `validityMinutes` | 15 ("vale por 15 minutos") |

O corpo termina com "Se não foi você, ignore este e-mail.".

- O código **nunca** entra no log: o log registra só o `userId` e o evento. No banco fica só o hash
  SHA-256 do código.
- Uma falha ao enfileirar o código não desfaz a conta: a tela permite reenviar.
- O **boas-vindas** (`welcome`) passa a sair **só na confirmação**, uma única vez, na passagem de
  pendente para confirmado. As contas que já existiam antes da feature são tratadas como confirmadas e
  não recebem nada.

## Recuperação de senha

1. A tela de login tem **Esqueci minha senha** (`/esqueci-senha`).
2. A resposta é sempre "Se houver uma conta com este email, enviamos as instruções para redefinir a
   senha.", exista ou não a conta. O email sai em segundo plano, então o tempo de resposta também é
   o mesmo.
3. O link é `https://<ambiente>/redefinir-senha#avabot_pwd_…`:
   - o token vai **depois do `#`**: o navegador não o envia ao servidor, então ele não aparece nos
     logs do ingress, do nginx nem da Cloudflare. A tela lê o token e o tira da barra de endereço;
   - no banco (`avabot_password_resets`) fica só o hash SHA-256 do token;
   - vale **1 hora** e **uma vez**. Um pedido novo cancela os links anteriores da conta;
   - no máximo **3 links por conta por hora**. Os pedidos a mais recebem a mesma resposta e não
     geram email.
4. Definir a senha nova libera o bloqueio de login por tentativas e envia o aviso de senha alterada.

## Modelos

Ficam em [`backend/AvaBot.Application/EmailTemplates/`](../backend/AvaBot.Application/EmailTemplates/README.md),
uma pasta por email com `subject.txt`, `body.html` e `body.txt`, mais a moldura comum
(`_layout.html` e `_layout.txt`). Os arquivos vão embutidos na API: mudar um texto exige só editar o
modelo e publicar de novo. O README da pasta explica a sintaxe e os campos de cada modelo.

Todo dado inserido no HTML (nome da pessoa, nome do agente) é codificado: um nome com `<script>`
aparece como texto. O teste `EmailTemplateRendererTest` confere os 16 modelos (inclusive a
`paymentNote`) e falha se faltar um campo.

## Configuração

| Chave | Variável de ambiente | Padrão | Descrição |
|---|---|---|---|
| `MailerSend:ApiToken` | `MailerSend__ApiToken` | vazio | Token com escopo *Email: Full access*. **Secreto.** Vazio desliga o envio. |
| `MailerSend:ApiUrl` | `MailerSend__ApiUrl` | `https://api.mailersend.com/v1/` | |
| `MailerSend:FromEmail` | `MailerSend__FromEmail` | `nao-responda@avabot.net` | Remetente, de um domínio verificado |
| `MailerSend:FromName` | `MailerSend__FromName` | `AvaBot` | |
| `MailerSend:ReplyToEmail` | `MailerSend__ReplyToEmail` | vazio | Endereço de resposta (suporte). Vazio: sem `reply_to`. |
| `MailerSend:TimeoutSeconds` | `MailerSend__TimeoutSeconds` | `10` | Prazo de cada chamada |
| `App:PublicUrl` | `App__PublicUrl` | `https://avabot.net` | Base de todos os links dos emails |
| `Email:SubjectPrefix` | `Email__SubjectPrefix` | vazio | Prefixo do assunto |

Por ambiente:

| Ambiente | `App:PublicUrl` | Remetente | Prefixo do assunto | Token |
|---|---|---|---|---|
| Produção | `https://avabot.net` | `AvaBot` | — | secret `AVABOT_MAILERSEND_API_TOKEN` (environment `production`) |
| Homologação | `https://homolog.avabot.net` | `AvaBot (Homologação)` | `[Homologação] ` | secret `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` (environment `homolog`) |
| Docker local | `http://localhost:5173` | `AvaBot (Docker)` | `[Docker] ` | `MAILERSEND_API_TOKEN` no `.env` (opcional) |
| Development | `https://avabot.net`, se não houver sobrescrita local | `AvaBot` | — | `MailerSend__ApiToken` no terminal (opcional) |

Em Development, para os links apontarem para o frontend local, defina `App__PublicUrl=http://localhost:5173`
(e, se quiser, `Email__SubjectPrefix="[Dev] "`) no terminal ou no `appsettings.Development.json` local.

Os dois tokens são **opcionais**: sem eles a pipeline passa, a API sobe e o log mostra
`email não enviado: envio desligado (<Modelo>, userId=…)`. Use um token próprio por ambiente: a
pipeline de homologação recusa um token igual ao de produção.

### Pré-requisitos na MailerSend

Ficam com o responsável pela conta:

1. Verificar o domínio `avabot.net` (SPF, DKIM e Return-Path na Cloudflare). Sem isso a API responde
   `422 #MS42207` e os emails falham.
2. Criar um token por ambiente, com escopo *Email: Full access*, e cadastrar nos environments do
   GitHub.
3. Sair do modo trial. Em trial a cota é de 100 emails por dia e os emails só chegam a destinatários
   do próprio domínio.

## Logs

Cada envio gera uma linha com o tipo do email, o id do usuário (ou o email mascarado, `r***@dominio`),
o resultado e o `x-message-id` da MailerSend, que localiza o email no painel da MailerSend. **Nunca**
entram o token da MailerSend, o link, o token de recuperação, o código de confirmação do e-mail nem o
corpo do email.

```bash
kubectl -n avabot logs deploy/avabot-api | grep -i "email"
```

Falhas transitórias (429, 5xx, timeout) têm até 3 tentativas, esperando o `retry-after` (no máximo
60 s) ou 5 s. Erros 401, 403 e 422 não se repetem.

## Limitações conhecidas

- **Fila em memória.** Os avisos e a recuperação saem por uma fila dentro da API (até 1000 emails).
  Um email que ainda está na fila se perde se a API reiniciar. Com a fila cheia, o email é
  descartado com aviso no log.
- **Logins abertos continuam valendo.** Depois de redefinir a senha, quem já estava logado
  continua logado até o token expirar, porque o projeto não revoga tokens. O aviso de senha
  alterada orienta a recuperar a senha se não foi a pessoa.
- Os links dos avisos de membros e de suspensão levam a `/admin/members` e `/admin/settings`, que
  abrem o agente selecionado no painel. O mesmo vale para o link `/admin/plan` dos emails de plano,
  de tokens e de pagamento; `/admin/purchases` não depende do agente selecionado.
