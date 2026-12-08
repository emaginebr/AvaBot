# Contrato de UI: Imagens prontas para o agente

## Cartão "Imagem do agente" (`AgentImageField`, identidade do agente)

Passa a aparecer para **todos os membros**. Hoje só o dono com o plano certo o vê.

1. **Prévia** de 72 px, como hoje, com uma legenda da opção em uso:
   - "Ava" ou "Bia" (imagem pronta);
   - "Imagem própria";
   - "Imagem padrão".
2. **Imagens prontas**: grupo de opções (`role="radiogroup"`) com miniaturas redondas de 56 px e o nome
   embaixo.
   - A opção em uso tem anel na cor da marca e `aria-checked="true"`.
   - Um clique escolhe e salva na hora, com indicador de carregamento na miniatura.
   - Escolher uma imagem pronta quando há imagem própria pede confirmação: "Trocar pela imagem da Bia? A
     imagem que você enviou será descartada." (Cancelar / Trocar).
   - Sucesso: toast "Imagem do agente atualizada.".
3. **Ou envie a sua**: botões "Enviar imagem" e "Remover", como hoje. "Remover" aparece quando há imagem
   própria ou pronta. A confirmação de remover continua a mesma.

Estados:
- **Membro não dono**: prévia, legenda e miniaturas só para ver, sem botões nem clique, com a nota "Só o
  dono do agente troca a imagem.".
- **Plano sem personalização**:
  - a prévia mostra a imagem padrão;
  - as miniaturas aparecem esmaecidas;
  - o `PlanLock` diz "O plano Gratuito não inclui imagem personalizada. Disponível a partir do plano
    Basic.";
  - não há ações.
- **Erro ao salvar**: mensagem em `role="alert"` abaixo do grupo, e a seleção volta à anterior.

## Onde a imagem aparece

Nada muda nos consumidores (chat do site, widget, chat do painel, seletor e lista de agentes): todos
seguem usando o `imageUrl`.
