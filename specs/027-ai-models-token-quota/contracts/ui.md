# Contrato de UI (027)

Painel em pt-BR, com os componentes de `components/admin/ui` e do dashboard. Nenhuma dependência
nova.

## Menu

- Item novo **"Modelos de IA"** (`/admin/ai-models`, ícone `spark`, `requiresAgent: true`), no grupo
  do agente, logo depois de "Configurações".

## Página "Modelos de IA" (`AiModelsPage`)

Cabeçalho: "Modelos de IA", com a descrição "Prompt de sistema e modelo que o agente usa para
responder."

1. **Cartão "Saldo de tokens do mês"**, só no modo AvaBot:
   - mostra "usado de cota", uma barra de progresso, o saldo, "Renova em 1º de janeiro" e as
     mensagens bloqueadas;
   - abaixo de 10% da cota, mostra o aviso "Saldo baixo";
   - esgotado, mostra o alerta "Saldo esgotado: o agente está respondendo 'Sistema não disponível'
     até a renovação."
2. **Cartão "Prompt de sistema"**:
   - textarea com contador de caracteres (máximo 20.000);
   - botão "Restaurar padrão", que pede confirmação e copia o padrão do catálogo.
3. **Cartão "Modelo"**:
   - grupo de opções "Modelos da AvaBot" e "Modelos próprios";
   - **AvaBot**: o texto "Usando {Qwen} · {qwen-plus}, fornecidos pela AvaBot. Incluídos na cota
     mensal de tokens." Se o sistema não estiver configurado, mostra um aviso.
   - **Próprios**:
     - opções de provedor (OpenAI (ChatGPT), Qwen, Claude);
     - select de modelo. Se o modelo atual do agente não estiver na lista, ele aparece com o
       rótulo "(atual)".
     - só no Qwen: opção "Compatível com OpenAI" ou "Compatível com Claude" e o campo URL, já
       preenchido com a URL padrão do tipo;
     - campo de chave no padrão atual da "Chave OpenAI": "Chave salva", substituir e remover; o
       valor nunca é exibido;
     - botão "Testar conexão", que mostra o resultado inline (sucesso ou erro) sem salvar.
4. **Botão "Salvar"**: mostra um toast de sucesso, e os erros de validação aparecem junto de cada
   campo.

Trocar o provedor limpa o campo de chave e avisa: "A chave salva do provedor anterior será
removida ao salvar."

## Cadastro do agente (`AgentForm`)

- Saem os campos "Prompt do sistema", "Modelo" e "Chave OpenAI".
- Na edição, entra uma nota com link: "Prompt e modelo ficam em Modelos de IA."

## Dashboard (`DashboardPage`)

- **Cartão "Converse com o agente"**: o `ChatWindow` do agente selecionado, com altura fixa
  (~520 px no desktop e tela cheia do cartão no celular), canal `panel` e sessão iniciada com os
  dados da conta. O botão "Nova conversa" reinicia a sessão.
  - Troca de agente fecha a conversa e abre outra.
  - Sem agente selecionado, mostra o estado vazio "Selecione um agente para conversar."
- **Saldo**: um KPI ou faixa com o saldo do mês do agente selecionado, no mesmo padrão do cartão
  de saldo, com link para "Modelos de IA". Aparece só no modo AvaBot.

## Sessões

- A lista de sessões ganha um selo de canal. As sessões do painel aparecem como "Painel".

## Acessibilidade

- Os grupos de opções usam `fieldset`/`legend`.
- A barra de saldo usa `role="progressbar"` com `aria-valuenow`, `min` e `max`.
- O resultado do "Testar conexão" fica num `aria-live="polite"`.
- O chat reaproveita os rótulos do `ChatWindow` existente.
