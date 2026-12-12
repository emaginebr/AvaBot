# Research: Aparência do agente configurada no painel e código de instalação

**Feature**: 039-widget-appearance-embed | **Date**: 2026-12-12

## Situação atual (levantada no código)

- `frontend/src/widget/entry.tsx` expõe `window.Avabot.init({ slug, greeting, color, agentAvatar, avatarImage, apiUrl, wsUrl })`. Toda a aparência vem do HTML do site.
- `ChatWidget` recebe `greeting` e `color` (padrão `#3668fc`) por props e busca `GET agents/{slug}/chat-config` (anônimo), que devolve nome efetivo, imagem e coleta de dados.
- `AvatarBubble` já tem o modo `compact` (110 px no celular) e o tamanho padrão de 220 px.
- `nginx.k8s.conf` já serve `/widget.js` sem cache longo (sempre a versão mais recente).
- A página de edição (`pages/admin/AgentFormPage.tsx`) usa `AgentForm` e `AgentImageField` / `AgentImagePresetPicker` (galeria do catálogo, que já lista as 8 imagens).

## R1 — Formato do código de instalação

**Decision**: uma única tag:

```html
<script src="https://avabot.net/widget.js" data-agent="SLUG" async></script>
```

O `widget.js` se inicializa sozinho lendo `document.currentScript.dataset.agent` e deriva a API da
origem do próprio script (`new URL(src).origin + '/api'`, `wss://` para o WebSocket). Assim o mesmo
código funciona em homologação (`homolog.avabot.net`) sem configuração.

**Rationale**: atende "no código HTML não deve ter nenhuma configuração" (FR-002): só a identificação.
A origem do script resolve o ambiente sem expor endereço técnico.

**Alternatives considered**: manter `Avabot.init({...})` só com o slug (exige script inline e dois
blocos); iframe (isola estilos, mas impede o avatar flutuante sobre a página e quebra o visual atual).

## R2 — Compatibilidade com o código antigo

**Decision**: `window.Avabot.init(options)` continua existindo. Lê só `slug`, `apiUrl` e `wsUrl`
(endereços continuam valendo para quem já os passa); `greeting`, `color`, `agentAvatar` e `avatarImage`
são ignorados. Uma trava (`#avabot-widget-host` já existente) impede duas instâncias quando a página
tem o código novo e o antigo, ou o código colado duas vezes.

**Rationale**: FR-003 e FR-013 — sites antigos continuam funcionando, com a aparência do painel.

## R3 — Onde guardar a aparência

**Decision**: 4 colunas novas em `avabot_agents` (migração `AddAgentWidgetAppearance`):
`widget_color varchar(7) null`, `widget_avatar_style smallint not null default 1`,
`widget_allow_close boolean not null default false`, `widget_greeting varchar(120) null`.
Nulo em cor/mensagem significa "padrão".

**Rationale**: é configuração 1:1 do agente, como as outras colunas do agente; sem tabela nova.

**Alternatives considered**: coluna `jsonb` única (sem validação no banco e destoa do resto do
modelo); tabela própria (join desnecessário para 4 campos).

## R4 — Gravação e permissão

**Decision**: os campos entram no `AgentInsertInfo` usado pelo `PUT agents/{id}` e são validados no
`AgentInsertInfoValidator` (cor `^#[0-9A-Fa-f]{6}$`, estilo 1–3, mensagem ≤ 120). A permissão é a
mesma de editar o agente. Sem regra de plano (cor, estilo, fechar e mensagem liberados em todos os
planos; imagem e nome seguem `customBranding`).

**Rationale**: reaproveita o salvamento existente da página de edição; nenhuma rota nova.

## R5 — Entrega ao widget

**Decision**: `GET agents/{slug}/chat-config` ganha `color`, `avatarStyle` (`large` | `small` |
`round`), `allowClose` e `greeting`, já com os padrões aplicados. A resposta recebe
`Cache-Control: public, max-age=60`.

**Rationale**: a rota já é a fonte pública do widget (FR-015: só dados de exibição). O cache curto
cumpre "até 5 minutos" (FR-012) com folga.

## R6 — Cor e contraste

**Decision**: o frontend calcula o texto sobre a cor com a luminância relativa (WCAG): branco se o
contraste com branco for ≥ 4,5, senão `#111827`. As variações (hover, fundo claro) saem de
`color-mix()` sobre a cor escolhida, em variáveis CSS (`--ava-primary`, `--ava-on-primary`) aplicadas
na raiz do widget e da página de chat. Função única em `frontend/src/utils/widgetColor.ts`.

**Rationale**: SC-005 (contraste mínimo 4,5:1) sem paleta manual.

## R7 — Estilos do avatar e botão de fechar

**Decision**: `AvatarBubble` recebe `variant: 'large' | 'small' | 'round'`:
- `large`: ilustração atual (220 px; 110 px no celular, como hoje com `compact`).
- `small`: a mesma ilustração com 120 px (80 px no celular).
- `round`: botão circular de 64 px com a imagem recortada (`object-cover`, foco no topo), borda na cor
  do chat.

Com `allowClose`, um botão "×" (rótulo acessível "Fechar assistente") aparece no canto do avatar.
Fechar grava `sessionStorage['avabot:closed:{slug}'] = '1'`, desmonta avatar, balão e janela; o widget
não aparece de novo naquela visita.

**Rationale**: FR-006 a FR-008 com o componente existente.

## R8 — Página de chat própria

**Decision**: `ChatPage` usa a cor do `chat-config` (cabeçalho, mensagens do visitante, botão
enviar). Estilo do avatar e fechar não se aplicam.

## R9 — Prévia no painel

**Decision**: a seção renderiza o `AvatarBubble` real em modo prévia (posição relativa, dentro de um
quadro que simula um site), com o balão e a cor, atualizando a cada mudança, sem salvar.

**Rationale**: FR-011; usa o mesmo componente do widget para não divergir.
