# Contrato de UI: Planos dos agentes

Painel em pt-BR, com o kit admin existente (`Card`, `RadioCardGroup`, `Alert`, `Button`, `useConfirm`,
`StatusBadge`, `PageHeader`, `States`).

## Cadastro do agente (`/admin/agents/new`)

- Primeiro cartão: **Plano**.
  - Alternância "Mensal" / "Anual (20% de desconto)".
  - Um cartão por plano ativo: nome, preço ("R$ 490/mês" ou "R$ 392/mês, cobrado R$ 4.704/ano"), tokens
    do mês ("1 milhão de tokens/mês" ou "Sem tokens incluídos") e a lista do que inclui, com ✓ / —
    para nome e imagem, Telegram, WhatsApp, Power BI e MCP.
  - Nenhum pré-selecionado; erro "Escolha um plano." ao salvar sem escolha.
  - Aviso fixo: "Nesta fase não há cobrança: o plano vale assim que você salvar."
- Gratuito selecionado: campo Nome desabilitado com "Ava" e a nota "No plano Gratuito o agente se
  chama Ava."; upload de imagem escondido.
- Edição (`/admin/agents/:id`): o plano não aparece no formulário; um `Alert` aponta para a página
  **Plano**.

## Página Plano (`/admin/plan`)

Item novo no menu, "Plano", ícone de cartão, só com agente selecionado.

1. **Plano atual**: nome, ciclo, "Renova em 07/01/2027", `StatusBadge` "Plano retirado" quando
   `planActive` é falso.
2. **Trocar plano** (só para o dono; membros veem "Só o dono do agente pode trocar o plano."): os mesmos
   cartões do cadastro com o atual marcado "Atual". Ao escolher outro:
   - sem perdas: confirmação simples "Trocar para o plano X?";
   - com perdas (`preview.lostFeatures`): `useConfirm` em tom de perigo, título "Trocar para o plano
     Basic?", lista "Serão desligados: Telegram, Power BI, MCP. As configurações ficam guardadas e
     voltam se você mudar de plano de novo." e, no Gratuito, "O agente passará a se chamar Ava, com a
     imagem padrão.".
   - sucesso: toast "Plano alterado para X." e recarga do agente selecionado (as travas mudam na hora).
3. **Histórico**: tabela Data, De, Para, Ciclo, Por.

## Travas por plano (`PlanLock`)

Nas páginas de Telegram, WhatsApp, Power BI e Chaves MCP, quando o plano do agente não inclui o
recurso: no lugar do conteúdo, um `Card` com ícone de cadeado, "O plano Basic não inclui o Telegram.",
"Disponível a partir do plano Pro." e o botão "Trocar plano" (→ `/admin/plan`). Para membros, o botão
some e aparece "Peça ao dono do agente para trocar o plano.".

Na página de Chaves MCP (por usuário): lista "Agentes que o MCP pode operar" e "Fora do plano" com o
nome e o plano de cada agente.

No menu, os itens de recursos fora do plano ganham um pequeno cadeado, mas continuam clicáveis.

## Modelos de IA e dashboard

- `QuotaCard` mostra "Tokens do plano: 1.200.000 de 3.000.000 restantes" e "Tokens avulsos:
  4.200.000"; barra só do mensal.
- Cartão novo **Tokens avulsos** (Modelos de IA, modo AvaBot): botões "1 milhão", "5 milhões", "10
  milhões" (só o dono), confirmação "Adicionar 5 milhões de tokens avulsos? Nesta fase não há
  cobrança.", toast "Tokens adicionados.", lista dos últimos pacotes.
- Gratuito/Basic sem avulso no modo AvaBot: `Alert` "Este plano não inclui tokens. Adicione tokens
  avulsos ou use modelos próprios.".

## Imagem do agente

- Cartão de identidade do agente (edição): prévia redonda 72 px, "Enviar imagem" (PNG, JPG ou WebP, até
  2 MB), "Remover"; recusas mostradas no campo. Só para o dono e com `features.customBranding`.
- Chat do site, widget, chat do dashboard e listas de agentes usam `imageUrl` ou
  `/images/ava-default.svg`, e `displayName` no lugar de `name`.
