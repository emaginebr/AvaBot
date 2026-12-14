# Contrato: painel, widget e e-mails

## Widget e chat do painel (`useChatWidget.ts`, `useChat.ts`)

- Entrega A: a URL do WebSocket leva `&resumeToken=` nos três pontos que montam a URL (nova sessão,
  retomada e nova conversa). Close `1008` → aviso "Esta conversa foi aberta em outra aba." sem
  reconectar sozinho.
- Entrega B: mensagem `refused` vira aviso do sistema no fim da conversa; o campo continua liberado
  (exceto `session_total` e `daily_cap`, que desabilitam o envio com o texto do aviso).
- O campo de texto limita 2.000 caracteres (`maxLength`) e mostra o contador a partir de 1.800.

## Painel (Agentes > Modelos de IA, card de saldo)

- Bloco "Proteção do canal público": teto diário em % (1–100) com o equivalente em tokens e o
  consumo de hoje; botão "Voltar ao padrão (10%)". Só o dono edita; membros veem.
- Resumo "Perguntas bloqueadas": hoje e 30 dias, por motivo (Ritmo, Tamanho, Teto diário, Saldo,
  Sessões/conexões) e por canal.

## E-mails (feature 025, só para o dono)

| Modelo | Quando | Uma vez por |
|---|---|---|
| `token-balance-low` | Saldo cai abaixo de 10% da cota do plano | dia |
| `token-balance-exhausted` | Pergunta bloqueada por saldo | dia |
| `daily-cap-reached` | Teto diário público atingido | dia |

Variáveis: `userName`, `agentName`, `availableTokens`, `dailyCapTokens`, `resetAt` (00:00 de Brasília),
`settingsUrl` (página de Modelos de IA), `plansUrl`.
