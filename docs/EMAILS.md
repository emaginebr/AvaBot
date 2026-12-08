# Emails transacionais

O AvaBot envia emails pela [MailerSend](https://www.mailersend.com), pela API REST v1 (feature 025).
São emails transacionais e **só de aviso**: nenhuma ação depende de um clique no email. A única
exceção é a recuperação de senha, cujo link serve para definir a senha nova.

## Os emails

| Email | Modelo | Quando sai | Quem recebe | Como sai |
|---|---|---|---|---|
| Boas-vindas | `welcome` | conta criada pelo cadastro (`POST auth/register`) | a pessoa | fila |
| Recuperação de senha | `password-reset` | "Esqueci minha senha" (`POST auth/password/forgot`) | o dono da conta, se ela existir e estiver ativa | fila |
| Senha alterada | `password-changed` | senha trocada na conta ou pelo link de recuperação | o dono da conta | fila |
| Convite | `agent-invite` | convite criado ou renovado (`POST agents/{id}/invites`) | o email convidado | **na hora** |
| Convite aceito | `invite-accepted` | convite aceito | quem convidou | fila |
| Agente suspenso | `agent-suspended` | o dono suspende o agente (painel ou MCP `definir_agente_ativo`) | cada membro, inclusive o dono | fila |
| Agente reativado | `agent-reactivated` | o dono reativa o agente | cada membro, inclusive o dono | fila |
| Membro removido | `member-removed` | o dono remove um membro | o membro removido | fila |
| Membro saiu | `member-left` | um membro sai do agente | o dono | fila |
| Troca de plano | `plan-changed` | o dono troca o plano do agente (`PUT agents/{id}/plan`): upgrade, downgrade ou troca de ciclo | só o dono do agente | fila |
| Compra de tokens | `tokens-purchased` | o dono compra um pacote de tokens avulsos (`POST agents/{id}/token-packs`) | só o dono do agente | fila |

Regras comuns:

- **Um destinatário por email.** Num aviso para vários membros, cada um recebe o seu e ninguém vê
  o endereço dos outros.
- **Contas inativas não recebem nada.**
- **Uma falha no email nunca desfaz a ação.** O cadastro, a suspensão, a troca de senha e o
  convite valem do mesmo jeito. No convite, o painel avisa e o link continua disponível para copiar
  (`emailStatus`: `sent`, `failed` ou `disabled`).
- Suspender ou reativar um agente que já está no estado pedido não envia nada.

## Troca de plano e compra de tokens

Feature 031. Os dois emails são o comprovante da ação e vão **só para o dono** do agente, nunca para
os outros membros. Hoje só o dono troca o plano e compra tokens, então o destinatário é quem fez a
ação. Uma falha no email não desfaz a troca nem a compra: fica só o registro no log.

Os dois trazem a frase fixa **"Nenhuma cobrança foi feita. A cobrança será ativada em breve, e você
será avisado antes."**, o botão "Ver o plano" (`/admin/plan`) e o link "Histórico de compras"
(`/admin/purchases`). Veja o histórico em [PLANS.md](PLANS.md#histórico-de-compras).

### `plan-changed`

Sai a cada troca de plano feita pelo dono:
- **upgrade**: plano de ordem maior (por exemplo, Basic → Business);
- **downgrade**: plano de ordem menor;
- **troca de ciclo**: mesmo plano, outro ciclo (mensal ↔ anual).

Não sai email na criação do agente (vale o de boas-vindas da conta, como antes), nem numa "troca" para
o mesmo plano e ciclo, que não acontece.

| Campo | Exemplo |
|---|---|
| assunto | `{{changeLabel}}: {{agentName}} agora está no plano {{toPlan}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `changeLabel` | Upgrade de plano / Downgrade de plano / Troca de ciclo |
| `fromPlan` / `toPlan` | Basic / Business |
| `cycleLabel` | mensal / anual (20% de desconto) |
| `amountLabel` | R$ 990,00 por mês / R$ 9.504,00 por ano / Gratuito |
| `featuresSummary` | "Recursos liberados: WhatsApp e MCP." / "Recursos desligados: Telegram. As configurações continuam guardadas e voltam se você mudar de plano de novo." / "Os recursos do plano não mudam." |
| `actorName`, `changedAt` | Rodrigo, 08/12/2026 10:00 |
| `planUrl`, `purchasesUrl` | `{App:PublicUrl}/admin/plan`, `{App:PublicUrl}/admin/purchases` |

O tipo da troca e a frase dos recursos chegam prontos ao modelo, porque o renderizador não tem
condicionais. Com ganhos e perdas ao mesmo tempo, `featuresSummary` traz as duas frases.

### `tokens-purchased`

Sai a cada pacote de tokens avulsos comprado; duas compras seguidas geram dois emails. Nesta fase o
pacote não tem preço, então o email mostra só a quantidade.

| Campo | Exemplo |
|---|---|
| assunto | `Tokens adicionados ao agente {{agentName}}` |
| `userName`, `agentName` | Rodrigo, Ava |
| `tokensLabel` | 5.000.000 tokens |
| `extraBalanceLabel` | 6.000.000 tokens avulsos (saldo avulso depois da compra) |
| `actorName`, `purchasedAt` | Rodrigo, 08/12/2026 10:00 |
| `planUrl`, `purchasesUrl` | `{App:PublicUrl}/admin/plan`, `{App:PublicUrl}/admin/purchases` |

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
aparece como texto. O teste `EmailTemplateRendererTest` confere os 11 modelos e falha se faltar um
campo.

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
entram o token da MailerSend, o link, o token de recuperação nem o corpo do email.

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
  abrem o agente selecionado no painel. O mesmo vale para o link `/admin/plan` dos emails de plano e
  de tokens; `/admin/purchases` não depende do agente selecionado.
