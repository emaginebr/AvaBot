# Quickstart: Planos dos agentes

Validação ponta a ponta em homologação (`https://homolog.avabot.net`) depois do deploy, com uma conta
de teste e `AvaBotModels` configurado (feature 027).

## 1. Migração dos agentes existentes

1. Abrir a lista de agentes: todos aparecem no plano **Max**, ciclo mensal, renovação daqui a um mês.
2. Num agente com Telegram configurado, mandar mensagem ao bot: ele responde normalmente (SC-006).

## 2. Cadastro com plano (US1)

1. Novo agente → tentar salvar sem plano: "Escolha um plano.".
2. Escolher **Gratuito**: o nome fica "Ava" e não é editável; salvar. O endereço público é `ava` (ou
   `ava-2`...).
3. Novo agente **Basic** "Atendimento Teste", anual: a página Plano mostra Basic, anual, renovação daqui
   a um ano; Modelos de IA mostra 0 tokens do plano.
4. Novo agente **Pro**: saldo do mês = 1.000.000.

## 3. Travas (US2)

1. No agente Basic, abrir Telegram, WhatsApp e Power BI: cada página mostra a trava com o plano mínimo
   (Pro, Business, Business + BI).
2. Pela API, `POST /telegram/{id}/setup` no agente Basic → 403 com `plan_feature_unavailable`.
3. Com uma chave MCP, `obter_agente` do agente Basic → erro "O plano Basic não inclui o MCP...";
   `listar_agentes` mostra o agente com `plano: Basic` e `mcp: false`.
4. No agente Gratuito, tentar renomear pela API → 403 com a mensagem do Gratuito.

## 4. Troca de plano (US3)

1. Agente Basic → Max: Telegram liberado na hora; saldo do mês = 10.000.000 − consumo do mês.
2. Configurar Telegram no Max; trocar para Basic: confirmação lista Telegram, Power BI e MCP; confirmar.
3. Mandar mensagem ao bot: nenhuma resposta. Voltar para Max: o bot volta a responder sem reconfigurar
   (SC-004).
4. Entrar como membro (não dono): a página Plano mostra o plano, sem botão de troca; a API devolve 403.

## 5. Tokens avulsos (US4)

1. Agente Gratuito em Modelos da AvaBot: o chat do dashboard responde "Sistema não disponível...".
2. Adicionar 1 milhão de tokens avulsos: o saldo avulso mostra 1.000.000; o chat responde; o avulso
   diminui.
3. Agente Pro com saldo mensal e avulso: conversar e conferir que só o mensal diminui.

## 6. Imagem (US5)

1. No agente Basic, enviar um PNG de 500 KB: aparece no chat público, no widget e no dashboard.
2. Enviar um PDF renomeado para `.png`: "Envie uma imagem PNG, JPG ou WebP.". Enviar 3 MB: "A imagem
   deve ter até 2 MB.".
3. Trocar o agente para Gratuito: o chat mostra "Ava" e a imagem padrão. Voltar para Basic: nome e
   imagem anteriores voltam.
