# MCP no AvaBot: gerenciar o agente com assistentes de IA

## O que é o MCP

MCP (Model Context Protocol) é um padrão aberto que permite a assistentes de IA, como o **Claude**, o
**Cursor** e o **VS Code**, usar ferramentas externas. O AvaBot oferece um servidor MCP: com ele, você
pede ao seu assistente, em linguagem natural, para configurar e acompanhar o seu agente.

## O que dá para fazer pelo MCP

- ajustar o prompt de sistema, a descrição e o modelo de IA do agente;
- adicionar, listar, reprocessar e remover documentos da base de conhecimento;
- fazer perguntas de teste ao agente e ver de onde veio a resposta;
- ler as conversas e as mensagens dos visitantes;
- configurar datasets e o schema do Power BI e ver o log de consultas;
- registrar o webhook do Telegram;
- cuidar do controle de acesso do WhatsApp (contatos e pedidos de acesso).

## Planos com MCP

O MCP está nos planos **Business**, **Business + BI** e **Max**.

## Como conectar

1. No painel, selecione o agente e abra **MCP** no menu.
2. Em **Tokens do agente**, clique em **Criar token** e dê um nome (por exemplo, "Claude do
   notebook").
3. Copie o token: ele aparece **uma única vez**.
4. No seu assistente de IA, adicione o servidor MCP do AvaBot com o endereço exibido na página e o
   token.

## Regras de segurança

- Cada token opera **só o agente dele**; nenhuma resposta traz dados de outro agente.
- Cada agente pode ter até **10 tokens ativos**. Crie um por assistente ou por máquina, para revogar
  um sem afetar os outros.
- Qualquer membro do agente cria, vê e revoga os tokens.
- O MCP **nunca lê nem grava credenciais** (chave de IA, segredos do Power BI, tokens do Telegram e
  do WhatsApp): elas são informadas só no painel.
- Pelo MCP não é possível excluir nem suspender o agente, trocar de plano nem comprar tokens: essas
  são ações do dono no painel.
