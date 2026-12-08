# Quickstart: MCP por agente

Validação em homologação (`https://homolog.avabot.net`) depois do deploy.

## 1. Chaves antigas

1. Com uma chave `avabot_mcp_...` criada antes, chamar o MCP: 401 "Esta chave não vale mais...".
2. "Minha conta" mostra o aviso com link para a página MCP.

## 2. Token do agente (US1)

1. Agente A (Business) → MCP → criar "Teste": valor aparece uma vez; lista mostra 1 de 10.
2. Configurar um cliente MCP com o token: `quem_sou_eu` mostra o agente A; `listar_documentos` sem
   `agentId` lista os documentos de A; `listar_agentes` e `criar_agente` não existem.
3. Revogar: a chamada seguinte → "Token inválido ou revogado.".
4. Agente B (Basic): a página MCP mostra a trava; a API de tokens devolve 403.
5. Descer A para Basic: chamadas com o token → mensagem do plano; voltar para Business: funciona.

## 3. Chat do painel (US2)

1. Dashboard, agente A, chat: "quantos documentos você tem?" → resposta com o número certo; registro
   de uso mostra `listar_documentos`, origem chat do painel.
2. "Adicione um documento chamado teste.md com o texto Olá" → aparece em Base de conhecimento.
3. "Remova o documento teste.md" → o agente pede confirmação; responder "sim" → removido. Repetir e
   responder outra coisa → não remove.
4. Membro não dono: "suspenda o agente" → "Só o dono do agente pode fazer isso.".
5. Agente B (Basic): pedido de gestão → explica que o plano não inclui o MCP.
6. Abrir o WebSocket do chat do painel sem `access_token` (ex.: pelo console) → recusado.
7. Chat público do agente A: "remova o documento X" → o agente não tem a função.
