# Quickstart: validar a proteção das conversas

Roteiro de verificação em homologação (`https://homolog.avabot.net`, API em `/api`). Use um agente de
teste com saldo. `wscat` (ou o console do navegador) para o WebSocket.

## 0. Pré-requisito (entrega B): origem real chega à API

1. Abra uma conversa no site e confira no banco: `select client_ip from avabot_chat_sessions order by chat_session_id desc limit 1;`
2. O IP deve ser o do seu acesso, **não** um IP interno do cluster (10.x/172.x). Se for interno, o
   `CF-Connecting-IP` não está chegando: pare e acione o `devops-engineer` (research R5).

## 1. Isolamento (entrega A)

1. Abra o chat do agente A no site, envie uma pergunta e pegue `sessionId` e `resumeToken` no cookie/DevTools.
2. `wscat -c "wss://homolog.avabot.net/api/ws/chat/{slugB}?sessionId={id}&channel=widget&resumeToken={token}"` → **404**.
3. `wscat -c ".../ws/chat/{slugA}?sessionId={id}&channel=widget"` (sem token) → **404**.
4. Mesmo comando com `resumeToken=` de outro Guid → **404**.
5. Recarregue a página do site → a conversa continua (histórico e respostas).
6. Abra o mesmo site em outra aba (mesmo cookie) → a primeira aba mostra "aberta em outra aba".

## 2. Webhook do WhatsApp (entrega B, homologação com WPP disponível ou chamada direta)

1. `curl -X POST .../api/whatsapp/{slug}/webhook -d '{...}'` sem `?token=` → **401**, nenhum log com o corpo.
2. Mesmo com `?token=errado` → **401**.

## 3. Ritmo e tamanho (entrega B)

1. No chat do site, envie 11 perguntas em menos de 1 minuto → a 11ª recebe o aviso "Aguarde um minuto",
   sem resposta da IA; o saldo não muda (Modelos de IA > saldo).
2. Em outra aba anônima (outra sessão), a conversa segue normal.
3. Cole um texto de 2.100 caracteres → o campo corta em 2.000; pelo `wscat`, envie 2.100 → `refused size`,
   conexão continua aberta.
4. `for i in $(seq 21); do curl -s -o /dev/null -w "%{http_code}\n" -X POST .../api/sessions/agents/{slug} -H 'Content-Type: application/json' -d '{"channel":"widget"}'; done`
   → a 21ª responde **429**.
5. Abra 6 conexões `wscat` ao mesmo tempo → a 6ª recebe **429**.

## 4. Teto diário (entrega B)

1. No painel, Modelos de IA > Proteção do canal público: ajuste o teto para 1%.
2. Converse no site até o consumo do dia passar do teto → nova pergunta recebe "indisponível no momento".
3. No chat de teste do painel, a conversa continua.
4. O dono recebe o e-mail "teto diário atingido" (uma vez só, mesmo repetindo o passo 2).
5. Tente salvar 0% e 101% → erro de validação. "Voltar ao padrão" → 10%.

## 5. Rastro (entrega B)

1. Painel: o card de bloqueios mostra os bloqueios dos passos 3 e 4 por motivo e canal.
2. Logs da API (`kubectl -n avabot-homolog logs deploy/avabot-api`): sem texto das perguntas, sem prompt e sem e-mail/telefone de visitante.

## Testes automatizados

- `dotnet test AvaBot.Tests` (de dentro de `backend/`): guard, limites, teto, e-mails únicos, handler do WebSocket.
- `AvaBot.Tests.API` (precisa de ambiente com banco): cenários HTTP de 429/401/404.
