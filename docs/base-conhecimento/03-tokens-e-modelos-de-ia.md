# Tokens de IA e modelos de IA do AvaBot

## O que são tokens

Tokens são a unidade de consumo dos modelos de inteligência artificial. Cada pergunta e cada resposta
do agente consome tokens (o texto de entrada e o de saída). Quanto maiores a pergunta, o contexto
buscado na base de conhecimento e a resposta, mais tokens são usados.

## Dois modos de usar a IA

Cada agente escolhe, na página **Modelos de IA** do painel, como vai responder:

- **Modelos da AvaBot** (padrão): a AvaBot fornece o modelo de IA. O agente gasta os tokens incluídos
  no plano e os tokens comprados. Você não precisa ter conta em nenhum provedor de IA.
- **Modelos próprios**: você informa a sua própria chave de API da **OpenAI (ChatGPT)**, do **Qwen**
  ou do **Claude**. O custo do provedor é pago diretamente por você, e o agente não gasta tokens da
  AvaBot (o consumo só é medido para acompanhamento). Disponível em todos os planos.

Todo agente novo nasce usando os modelos da AvaBot. A chave própria é guardada cifrada e nunca é
exibida depois de salva.

## Tokens incluídos no plano

| Plano | Tokens da AvaBot a cada 30 dias |
|---|---|
| Gratuito | 0 |
| Basic | 0 |
| Pro | 1 milhão |
| Business | 3 milhões |
| Business + BI | 5 milhões |
| Max | 10 milhões |

A cada período pago de 30 dias, o agente recebe um **lote** de tokens com a cota do plano. O lote do
plano vale até o fim daquele período: tokens não usados **não acumulam** para o período seguinte.

## Pacotes de tokens avulsos

Em qualquer plano, o dono do agente pode comprar pacotes de tokens na página **Tokens de IA**:

| Pacote | Preço |
|---|---|
| 2 milhões de tokens | R$ 9,90 |
| 5 milhões de tokens | R$ 24,75 |
| 10 milhões de tokens | R$ 49,50 |

- O pagamento é por PIX, boleto ou cartão de crédito.
- Os tokens entram **só depois da confirmação do pagamento** (no cartão aprovado, na hora) e já valem
  na mensagem seguinte.
- Cada pacote comprado vale por **30 dias** a partir da confirmação do pagamento.
- No Gratuito e no Basic, que não incluem tokens, comprar pacotes é a forma de usar os modelos da
  AvaBot (a outra é usar a sua própria chave).

## Ordem de consumo dos tokens

O agente gasta primeiro os tokens que **vencem antes**, sejam do plano ou comprados. Assim, nada é
desperdiçado à toa.

## O que acontece quando os tokens acabam

Se o agente usa os modelos da AvaBot e não tem mais tokens disponíveis, ele deixa de responder e o
visitante vê a mensagem "Sistema não disponível no momento. Tente novamente mais tarde.". As
mensagens recusadas aparecem como "mensagens bloqueadas" no painel. Para voltar a responder, compre
um pacote de tokens, espere o próximo lote do plano ou passe a usar a sua própria chave de IA.

## Onde ver o saldo

A página **Tokens de IA** mostra os tokens disponíveis (do plano e comprados), a próxima expiração, o
próximo crédito do plano (no anual), o consumo do mês, as mensagens bloqueadas e a lista dos lotes
recebidos (recebidos, usados, restantes, data de recebimento e de expiração). O painel inicial também
mostra o saldo disponível e a próxima expiração.

O teto diário de tokens, os limites do atendimento e o resumo das perguntas bloqueadas por proteção
não ficam em **Tokens de IA**: eles estão na página **Segurança**, e a página de tokens traz um link
para ela.

## Quanto rende 1 milhão de tokens

Depende do tamanho das perguntas, das respostas e dos trechos da base de conhecimento usados em cada
resposta. Conversas curtas sobre uma base pequena consomem bem menos do que respostas longas ou
consultas ao Power BI. O painel mostra o consumo real por dia e por agente, o que ajuda a escolher o
plano ou o pacote.

## Provedores de IA aceitos com chave própria

- **OpenAI (ChatGPT)**: informe a chave e o modelo.
- **Qwen**: informe a chave, o modelo e o formato (compatível com OpenAI ou com Claude); o endereço
  pode ser ajustado.
- **Claude (Anthropic)**: informe a chave e o modelo.
