# Canais de atendimento do AvaBot: site, widget, Telegram e WhatsApp

## Onde o agente atende

| Canal | Disponível a partir do plano |
|---|---|
| Página de chat do agente (endereço próprio) | Gratuito |
| Widget de chat para o seu site | Gratuito |
| Chat com o agente no painel | Gratuito |
| Telegram | Pro |
| WhatsApp | Business |

## Página de chat do agente

Todo agente tem um endereço público próprio no AvaBot, no formato `avabot.net/chat/nome-do-agente`.
Basta compartilhar o link para que clientes conversem com o agente. As respostas aparecem em tempo
real, enquanto são escritas.

## Widget de chat para o site

O widget é um botão de chat que fica no canto do seu site e abre a conversa com o agente, com o nome
e a imagem dele. É a forma mais comum de colocar o agente para atender os visitantes do site.

### Como instalar o agente no seu site

1. No painel, com o agente selecionado, abra **Agentes > Aparência**.
2. Na caixa **Instalar no seu site**, clique em **Copiar**.
3. Cole o código no seu site, antes do fim da página, em todas as páginas onde o agente deve
   aparecer. Se o site é feito por outra pessoa ou empresa, basta enviar o código para ela.

O código é o mesmo para sempre: ele só diz qual é o seu agente. Não é preciso alterar nada nele.

### A aparência é definida no painel

Tudo o que o visitante vê é escolhido no painel, na mesma seção:
- **Cor do chat**: a cor do topo da conversa, das mensagens do visitante e do botão de enviar. O
  texto sobre ela fica claro ou escuro sozinho, para ser sempre fácil de ler. O padrão é o azul do
  AvaBot.
- **Estilo do avatar**: **Grande** (o padrão), **Pequeno** ou **Redondo** (um círculo pequeno com a
  imagem do agente).
- **Permitir que o visitante feche o agente**: mostra um **×** no avatar. Quem fecha deixa de ver o agente
  só naquela página: ao recarregar ou abrir outra página do site, ele aparece de novo.
- **Mensagem do balão**: o texto que aparece ao lado do avatar, com até 120 caracteres. O padrão é
  "Olá! Como posso ajudar?".
- **Imagem**: escolha uma das imagens prontas da galeria ou envie a sua.

Uma prévia mostra o resultado antes de salvar. Depois de salvar, o seu site passa a mostrar a nova
aparência **em poucos minutos, sem mexer no site**.

Se o seu site ainda usa o código antigo de instalação, ele continua funcionando e já segue a
aparência escolhida no painel. Para novas páginas, use o código da caixa **Instalar no seu site**.

## Coleta de dados do visitante

Em todos os planos, o agente pode pedir **nome**, **e-mail** e **telefone** do visitante antes ou
durante a conversa. Cada dado é ligado ou desligado nas configurações do agente. Os dados aparecem no
histórico de conversas do painel e ajudam o agente a personalizar o atendimento.

## Retomada da conversa

O visitante que volta ao site pode continuar a conversa anterior com o agente, sem preencher os dados
de novo.

## Telegram

A partir do plano **Pro**, o agente atende num bot do Telegram:
1. No Telegram, converse com o **@BotFather**, envie `/newbot`, escolha o nome e o usuário do bot
   (terminado em `bot`) e copie o token que ele devolve.
2. No painel do AvaBot, abra **Telegram** no menu do agente e informe o nome e o token do bot.
3. Salve e clique para **registrar o webhook**: a partir daí, o bot passa a responder com a base do
   agente. A mesma página mostra a situação da conexão com o Telegram.

Cada agente tem o seu próprio bot. Se o plano deixar de incluir o Telegram, a configuração fica
guardada e volta a funcionar ao subir de plano.

## WhatsApp

O WhatsApp faz parte dos planos **Business**, **Business + BI** e **Max**. Ele tem **controle de
acesso por número**: o agente pode atender qualquer pessoa ou só os contatos autorizados. No modo
restrito, quem não está autorizado recebe frases prontas e pode pedir acesso, que o dono aprova ou
rejeita no painel.

**Situação atual**: a conexão com o WhatsApp está **temporariamente indisponível** no AvaBot. Os
demais canais (site, widget e Telegram) funcionam normalmente. Para saber a previsão de retorno, fale
com a equipe da AvaBot.

## Limites da conversa e respostas automáticas

Para proteger o atendimento contra abusos, a conversa tem alguns limites. Quem conversa normalmente
não percebe nenhum deles. Quando um limite é atingido, o sistema responde sozinho com um aviso curto,
sem usar a IA e sem gastar tokens do agente.

Os números abaixo são os **valores padrão**. O dono de cada agente pode ajustá-los no painel, na
página **Segurança**, dentro de faixas permitidas (veja "Proteção do atendimento e teto diário de
tokens"). Por isso, um agente pode ter limites diferentes dos citados aqui.

| O que aconteceu | Resposta automática |
|---|---|
| Muitas perguntas seguidas (padrão: mais de 10 em 1 minuto) | "Você enviou muitas perguntas seguidas. Aguarde um minuto e tente de novo." |
| A conversa chegou ao limite de perguntas (padrão: 100) | "Esta conversa atingiu o limite de perguntas. Inicie uma nova conversa mais tarde." |
| Pergunta com mais de 2.000 caracteres | "Sua pergunta passou de 2.000 caracteres. Resuma e envie de novo." |
| Muitas conversas novas iniciadas da mesma rede (padrão: mais de 20 por hora) | "Muitas conversas iniciadas. Tente novamente mais tarde." |
| Muitas conversas abertas ao mesmo tempo (padrão: mais de 5 da mesma rede) | "Muitas conversas abertas ao mesmo tempo. Feche alguma e tente de novo." |
| O agente atingiu o limite de uso do dia ou ficou sem tokens | "O atendimento está indisponível no momento. Tente novamente mais tarde." |
| A mesma conversa foi aberta em outra aba do navegador | "Esta conversa foi aberta em outra aba." |

Dicas para quem conversa com o agente:
- O campo de texto mostra quantos caracteres faltam quando a pergunta passa de 1.800 caracteres.
- Depois do aviso de "aguarde", basta esperar um minuto e perguntar de novo, na mesma conversa.
- Se a conversa chegou ao limite de perguntas, inicie uma nova conversa mais tarde.
- A conversa fica ativa em uma aba só. Para continuar, use a aba mais recente.

No **Telegram** e no **WhatsApp**, vale por padrão o limite de **10 mensagens por minuto por
contato**, que o dono pode ajustar em **Segurança** (de 1 a 60). As mensagens além do limite não
são respondidas pela IA, e o contato recebe no máximo um aviso de "aguarde" por minuto.

O tamanho máximo da pergunta (2.000 caracteres) é o mesmo para todos os agentes e não muda.

## Chat no painel

No painel, há um chat com o próprio agente selecionado. Quem está logado pode testar o agente e
também pedir tarefas administrativas, como "adicione este documento" ou "mostre as últimas
conversas", e o agente executa sobre si mesmo.

## Histórico de conversas

Em **Conversas**, o painel lista todas as sessões do agente, de todos os canais, com os dados do
visitante e as mensagens trocadas.
