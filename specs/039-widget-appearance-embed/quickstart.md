# Quickstart: validar a feature 039 em homologação

Pré-requisito: deploy em `https://homolog.avabot.net` e um agente ativo.

| # | Cenário | Resultado esperado |
|---|---|---|
| 1 | Abrir a edição do agente | Seção "Aparência e instalação" com o código `<script src="https://homolog.avabot.net/widget.js" data-agent="…" async></script>` |
| 2 | Clicar em "Copiar" | Toast "Código copiado"; o conteúdo colado é exatamente o da caixa |
| 3 | Colar o código numa página HTML em branco e abrir | Avatar grande, azul atual, balão "Olá! Como posso ajudar?", sem × |
| 4 | Trocar a cor para `#0f766e`, estilo "Redondo", ligar o fechar, mensagem nova; salvar | Prévia muda antes de salvar; salvo sem erro |
| 5 | Recarregar a página do passo 3 (até 5 min) | Círculo com a imagem, borda verde-azulada, × visível, mensagem nova; cabeçalho e mensagens do visitante na cor |
| 6 | Clicar no × | Avatar e balão somem; recarregar a página: continuam ocultos |
| 7 | Abrir a página numa janela anônima | Agente aparece de novo |
| 8 | Estilo "Pequeno" | Ilustração menor no computador e no celular |
| 9 | Cor muito clara (`#fde68a`) | Texto do cabeçalho fica escuro e legível |
| 10 | Página com o código antigo (`Avabot.init` com `color` e `greeting`) | Agente aparece com a aparência do painel, não a do HTML |
| 11 | Código colado duas vezes | Um único avatar |
| 12 | Galeria de imagens | Ava, Bia, Lia, Zoe, Leo, Kai, Davi e Gui |
| 13 | Cor `azul` via API (`PUT agents/{id}`) | `400` "Cor inválida. Use o formato #RRGGBB." |
| 14 | Membro sem permissão de editar | Vê e copia o código; campos de aparência desabilitados |
| 15 | Agente suspenso | O código instalado não mostra nada |
| 16 | `/chat/{slug}` | Usa a cor escolhida |
