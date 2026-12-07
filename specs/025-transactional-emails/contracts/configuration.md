# Contrato de configuração: emails

## Chaves novas

| Chave (`appsettings`) | Variável de ambiente | Secreta | Padrão (`appsettings.json`) | Descrição |
|---|---|---|---|---|
| `MailerSend:ApiToken` | `MailerSend__ApiToken` | **Sim** | `""` | Token da MailerSend com escopo *Email: Full access*. Vazio desliga o envio (R7). |
| `MailerSend:ApiUrl` | `MailerSend__ApiUrl` | Não | `https://api.mailersend.com/v1/` | |
| `MailerSend:FromEmail` | `MailerSend__FromEmail` | Não | `nao-responda@avabot.net` | Remetente, de um domínio verificado na MailerSend |
| `MailerSend:FromName` | `MailerSend__FromName` | Não | `AvaBot` | |
| `MailerSend:ReplyToEmail` | `MailerSend__ReplyToEmail` | Não | `""` | Endereço de resposta (suporte). Vazio: sem `reply_to`. |
| `MailerSend:TimeoutSeconds` | `MailerSend__TimeoutSeconds` | Não | `10` | Prazo de cada chamada. Fica abaixo dos 30 s da skill porque o convite espera o envio. |
| `App:PublicUrl` | `App__PublicUrl` | Não | `https://avabot.net` | Base dos links dos emails, sem `/` final (R6) |
| `Email:SubjectPrefix` | `Email__SubjectPrefix` | Não | `""` | Prefixo do assunto em cada ambiente |

## Valores por ambiente

| Arquivo | `App:PublicUrl` | `MailerSend:FromName` | `Email:SubjectPrefix` | Token |
|---|---|---|---|---|
| `appsettings.json` (base e produção) | `https://avabot.net` | `AvaBot` | `""` | secret `AVABOT_MAILERSEND_API_TOKEN` (opcional) |
| `appsettings.Homolog.json` | `https://homolog.avabot.net` | `AvaBot (Homologação)` | `[Homologação] ` | secret `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` (opcional) |
| `appsettings.Development.json` | `http://localhost:5173` | `AvaBot (Dev)` | `[Dev] ` | vazio (desligado). Quem quiser testar exporta `MailerSend__ApiToken` no terminal. |
| `appsettings.Docker.json` | `http://localhost:5173` | `AvaBot (Docker)` | `[Docker] ` | vazio, ou `MAILERSEND_API_TOKEN` no `.env` local |

`appsettings.Development.json` tem mudanças locais do usuário, que não vão para commit. As chaves
novas entram só pela base (`appsettings.json`), e o arquivo de Development ganha apenas o trecho
acima, aplicado sem mexer no restante.

## Pipelines

| Pipeline | Secret do GitHub | Chave no Secret do cluster | Obrigatório |
|---|---|---|---|
| `deploy-prod.yml` | `AVABOT_MAILERSEND_API_TOKEN` | `MailerSend__ApiToken` | Não: vazio fica de fora do Secret, e o envio fica desligado. |
| `deploy-homolog.yml` | `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` | `MailerSend__ApiToken` | Não. Se os dois estiverem preenchidos, a trava da feature 024 recusa valor igual ao de produção. |

Os dois workflows já descartam chaves vazias na montagem do Secret, porque um secret opcional que
não foi cadastrado fica de fora. Basta incluir o par `MailerSend__ApiToken:<SECRET>` na lista.

## Arquivos de exemplo

- `.env.prod.example`: `AVABOT_MAILERSEND_API_TOKEN=` com comentário.
- `.env.homolog.example`: `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN=` com comentário.
- `.env.example` (compose local): `MAILERSEND_API_TOKEN=` opcional, mapeado no `docker-compose.yml`
  para `MailerSend__ApiToken`.

## Pré-requisitos na MailerSend (responsável pela conta)

1. Domínio `avabot.net` verificado (SPF, DKIM e Return-Path na Cloudflare). Sem isso, a API responde
   `422 #MS42207`.
2. Um token por ambiente, com escopo *Email: Full access*.
3. Conta aprovada (sair do modo trial). Em trial, a cota é de 100 emails por dia, e os emails só
   chegam a destinatários do próprio domínio.
