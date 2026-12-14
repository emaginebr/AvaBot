# Proteção do atendimento e teto diário de tokens do AvaBot

## Por que existe a proteção

Um agente público pode receber perguntas de qualquer pessoa, inclusive de robôs que disparam
perguntas sem parar. Para que um ataque não gaste todos os tokens do mês e tire o agente do ar, o
AvaBot limita o ritmo das conversas e define um **teto diário** de consumo para o atendimento
público. Visitantes que conversam normalmente não percebem nenhuma mudança.

## O que é o teto diário

O teto diário é a quantidade máxima de tokens que o atendimento público do agente pode consumir em um
dia. Quando o teto é atingido, novas perguntas recebem a mensagem "O atendimento está indisponível no
momento. Tente novamente mais tarde." e não consomem tokens até a virada do dia. A resposta que já
estava sendo escrita termina normalmente.

## Onde o teto vale

| Canal | Conta para o teto diário? |
|---|---|
| Página de chat do agente | Sim |
| Widget de chat no site | Sim |
| Telegram | Sim |
| WhatsApp | Sim |
| Chat de teste do painel | Não |

O chat de teste do painel continua funcionando mesmo com o teto atingido, enquanto houver saldo no
mês. Assim, o dono e os membros conseguem testar o agente a qualquer momento.

## Valor padrão do teto

O padrão é **10% da cota mensal de tokens do plano** por dia.

| Plano | Base do teto | Teto padrão por dia |
|---|---|---|
| Gratuito | 1 milhão de tokens | 100 mil tokens |
| Basic | 1 milhão de tokens | 100 mil tokens |
| Pro | 1 milhão de tokens | 100 mil tokens |
| Business | 3 milhões de tokens | 300 mil tokens |
| Business + BI | 5 milhões de tokens | 500 mil tokens |
| Max | 10 milhões de tokens | 1 milhão de tokens |

Nos planos sem cota mensal (Gratuito e Basic), a base do cálculo é de **1.000.000 de tokens**.

Se o teto do dia for maior que o saldo restante, vale o que acabar primeiro.

## Teto com modelo próprio

O teto diário vale também para quem usa o **modelo próprio**, com a sua própria chave de IA. A base é
a mesma (10% da cota mensal do plano), medida pelos tokens consumidos. Assim, um ataque não gera um
custo alto na conta que você mantém com o fornecedor do modelo.

## Como alterar o teto

1. No painel, com o agente selecionado, abra **Segurança** no menu, logo depois de **Aparência**.
2. No cartão **Teto diário de tokens**, escolha o teto entre **1% e 100%** da cota mensal do
   plano. O painel mostra quantos tokens isso representa e quanto já foi consumido hoje.
3. Salve. O novo valor vale na hora.

- Só o **dono do agente** altera o teto. Os membros veem o valor, mas não editam.
- O teto **não pode ser desligado**. Em dias de campanha, com mais movimento, aumente o percentual.
- O botão **Voltar ao padrão** restaura os 10%.
- Se o teto for reduzido no meio do dia e o consumo de hoje já tiver passado do novo valor, o
  atendimento público para até a virada do dia.

O teto diário saiu da página **Tokens de IA**. Lá ficou apenas um aviso com o link para
**Segurança**.

## Quando o teto zera

O teto zera todos os dias à **meia-noite, no horário de Brasília**.

## Avisos por e-mail ao dono

O dono do agente recebe um e-mail quando:
- o saldo de tokens fica **baixo** (abaixo de 10% da cota do plano);
- o saldo de tokens **acaba** e uma pergunta é bloqueada;
- o **teto diário** é atingido.

Cada tipo de aviso chega **no máximo uma vez por dia**. Os e-mails vão só para o dono, não para os
membros, e trazem o link para ajustar o teto ou comprar tokens.

## Perguntas bloqueadas

O cartão **Perguntas bloqueadas**, na página **Segurança**, mostra quantas perguntas foram recusadas
**hoje** e nos **últimos 30 dias**, separadas:
- **por motivo**: ritmo (muitas perguntas seguidas), tamanho (pergunta longa demais), teto diário,
  saldo e sessões ou conexões em excesso;
- **por canal**: site, Telegram e WhatsApp.

Perguntas bloqueadas não consomem tokens. Muitos bloqueios num mesmo dia podem indicar um ataque ou a
necessidade de aumentar o teto.

## Limites do atendimento ajustáveis por agente

Além do teto diário, o atendimento tem limites de ritmo. Cada agente pode ter os seus próprios
valores; quem não altera nada fica com o padrão do sistema. As respostas automáticas de cada caso
estão em "Canais de atendimento".

| Limite | Padrão | Pode variar de |
|---|---|---|
| Perguntas por minuto, por conversa (no site) | 10 | 1 a 60 |
| Perguntas por conversa (no site) | 100 | 10 a 1.000 |
| Conversas novas por hora, da mesma rede | 20 | 1 a 500 |
| Conexões ao mesmo tempo, da mesma rede | 5 | 1 a 50 |
| Mensagens por minuto, por contato, no Telegram e no WhatsApp | 10 | 1 a 60 |
| Tamanho da pergunta | até 2.000 caracteres | não muda |

### Como alterar um limite

1. No painel, com o agente selecionado, abra **Segurança**.
2. No cartão **Limites do atendimento**, digite o novo valor no limite desejado e clique em
   **Salvar**.
3. Para desfazer, clique em **Voltar ao padrão**. O selo **Padrão** indica os limites que estão com
   o valor do sistema.

- Só o **dono do agente** altera os limites. Os membros veem os valores, mas não editam, e a página
  mostra "Só o dono do agente altera os limites."
- Os limites **não podem ser desligados**. Valores fora da faixa são recusados e nada é gravado.
- Todos os planos podem ajustar os limites, dentro das faixas.
- O novo valor vale **na ação seguinte**. A contagem do minuto ou da hora em andamento recomeça do
  zero. O total de perguntas de uma conversa não recomeça.
- Se o limite aumentar, quem estava bloqueado volta a ser atendido assim que o novo valor permitir.
- Cada agente tem os seus limites: o movimento de um agente não consome o limite de outro, inclusive
  o de conexões ao mesmo tempo.
- Toda alteração fica registrada para consulta do suporte.
- Pelo assistente de IA (MCP), a consulta do agente mostra os limites em uso, mas não permite
  alterá-los.

## Segurança das conversas

- Cada conversa do site só pode ser continuada pelo navegador de quem a iniciou. Ninguém mais lê,
  continua ou encerra a conversa de outra pessoa.
- Abrir a mesma conversa em outra aba fecha a aba anterior.

## WhatsApp: conecte o número de novo

O endereço que recebe as mensagens do WhatsApp agora exige um **segredo**, criado automaticamente ao
conectar o número. Isso impede que alguém simule mensagens em nome do seu número. Um número conectado
**antes desta versão** precisa ser **conectado de novo** no painel, em **WhatsApp**, para gerar o
segredo e voltar a receber mensagens.
