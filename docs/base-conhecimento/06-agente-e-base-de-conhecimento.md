# Como configurar o agente e a base de conhecimento no AvaBot

## Criar um agente

O primeiro agente da conta é criado pelo assistente **"Crie seu agente"**, logo depois da
confirmação do e-mail:
1. **Dados básicos**: nome do agente (obrigatório), descrição curta e imagem pronta (opcionais).
2. **Selecionar plano**: escolha entre Gratuito, Basic, Pro, Business, Business + BI e Max, mensal
   ou anual.
3. **Pagamento**: só nos planos pagos, por PIX, boleto ou cartão de crédito.

Os agentes seguintes são criados em **Agentes > Novo agente**. Todo agente nasce no Gratuito e passa
para o plano pago assim que o primeiro pagamento é confirmado.

## Nome, descrição e imagem

- O **nome** e a **imagem** podem ser personalizados a partir do plano Basic. No Gratuito, o agente
  aparece como "Ava", com a imagem padrão.
- A imagem pode ser uma **personagem pronta** ou uma **imagem própria** em PNG, JPG ou WebP, de até
  2 MB. A galeria tem **8 imagens prontas**: Ava, Bia, Lia, Zoe, Leo, Kai, Davi e Gui.
- A **descrição** explica o que o agente faz.
- O agente tem um **endereço público** (slug) gerado a partir do nome, que não muda ao trocar de plano.

## Aparência e instalação no site

A página **Agentes > Aparência** do painel reúne tudo o que é preciso para colocar o agente no seu
site. A mesma aparência vale para o chat de teste que aparece no painel:
1. **Instalar no seu site**: clique em **Copiar** e cole o código no seu site. O código não tem
   nenhuma configuração; ele só identifica o agente.
2. **Cor do chat**: escolha a cor da conversa (o padrão é o azul do AvaBot). O texto fica legível
   sobre qualquer cor.
3. **Estilo do avatar**: **Grande** (padrão), **Pequeno** ou **Redondo**.
4. **Permitir que o visitante feche o agente**: mostra um **×** no avatar; quem fecha só volta a ver o
   agente numa nova visita. Vem desligado.
5. **Mensagem do balão**: até 120 caracteres; o padrão é "Olá! Como posso ajudar?".
6. **Imagem**: uma das 8 imagens prontas ou uma imagem própria.

Uma prévia mostra como o agente vai ficar. Ao **Salvar**, os sites onde o agente já está instalado
mudam de aparência sozinhos, em poucos minutos, sem mexer no site. Cor, estilo, botão de fechar e
mensagem estão disponíveis em todos os planos; nome e imagem personalizados seguem a regra do plano.

## Prompt de sistema (personalidade)

O prompt de sistema é o texto que define quem o agente é: tom de voz, o que ele pode e não pode
responder, como cumprimenta, quando encaminhar para um humano. Ele fica em **Modelos de IA** e vem
preenchido com um prompt padrão, que você pode adaptar ao seu negócio.

Dicas para um bom prompt:
- diga o nome da empresa e o papel do agente;
- defina o tom (formal, descontraído, técnico);
- diga o que fazer quando a resposta não estiver na base (por exemplo, indicar o contato da empresa);
- liste assuntos proibidos ou regras importantes.

## Base de conhecimento

A base de conhecimento é o conjunto de documentos que o agente usa para responder.
- Formato aceito: **Markdown (.md)**, até **10 MB** por arquivo.
- Depois do envio, o documento é processado em segundo plano e fica com a situação **pronto**. Se der
  erro, ele pode ser reprocessado.
- O agente busca nos documentos os trechos mais relacionados à pergunta e responde com base neles.
- Documentos podem ser removidos a qualquer momento; o agente deixa de usá-los na hora.
- A busca da base pode ser testada no painel, em **Base de conhecimento > Buscar**.

## Dicas para documentos que funcionam bem

- Um documento por assunto (produtos, preços, políticas, perguntas frequentes).
- Títulos e subtítulos claros, com seções curtas que façam sentido sozinhas.
- Use as palavras que o cliente usaria na pergunta.
- Mantenha preços, prazos e políticas atualizados: o agente responde com o que está na base.
- Documentos em PDF ou Word podem ser convertidos para Markdown antes do envio.

## Testar o agente

Em **Base de conhecimento > Testar**, você faz uma pergunta e vê a resposta do agente com os trechos
da base que ele usou e, nos planos com BI, as consultas ao Power BI. O teste não aparece no histórico
de conversas.

## Suspender e reativar o agente

Agentes **não são excluídos**. O dono pode **suspender** o agente, que para de responder em todos os
canais e mantém todos os dados e membros, e reativá-lo a qualquer momento. Todos os membros recebem
um e-mail quando o agente é suspenso ou reativado.
