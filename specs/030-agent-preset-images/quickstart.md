# Quickstart: Imagens prontas para o agente

Validação em homologação (`https://homolog.avabot.net`), depois do deploy.

1. Agente A (Basic ou superior), como dono: o cartão "Imagem do agente" mostra a galeria com Ava e Bia.
2. Escolher "Bia":
   - a prévia e o seletor de agentes mostram a Bia;
   - o chat público `/chat/{slug}` mostra a Bia no cabeçalho e nas mensagens;
   - o widget num site de teste também.
3. Escolher "Ava": a imagem troca em todos os lugares ao recarregar, sem ficar presa no cache.
4. Enviar um arquivo próprio: a galeria fica sem opção marcada e a legenda diz "Imagem própria".
5. Escolher "Bia" de novo:
   - aparece a confirmação de descarte;
   - Cancelar mantém a imagem própria;
   - Trocar aplica a Bia.
6. "Remover": volta à imagem padrão.
7. Membro não dono: vê a imagem e "Bia", sem poder trocar. `PUT /agents/{id}/image/preset` responde 403.
8. Agente B (Gratuito): a galeria aparece travada com o aviso do plano e a API responde 403
   `plan_feature_unavailable`.
9. Rebaixar A para Gratuito:
   - o chat mostra a imagem padrão;
   - ao voltar para Basic, a Bia reaparece sem nova escolha.
