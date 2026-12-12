# Data Model: Aparência do agente

**Feature**: 039-widget-appearance-embed

## `avabot_agents` — colunas novas (migração `AddAgentWidgetAppearance`)

| Coluna | Tipo | Nulo | Padrão | Regra |
|---|---|---|---|---|
| `widget_color` | `varchar(7)` | sim | `null` (= `#3668fc`) | `#RRGGBB` |
| `widget_avatar_style` | `smallint` | não | `1` | `1` grande, `2` pequeno, `3` redondo |
| `widget_allow_close` | `boolean` | não | `false` | — |
| `widget_greeting` | `varchar(120)` | sim | `null` (= "Olá! Como posso ajudar?") | texto livre, sem HTML, ≤ 120 |

Agentes existentes ficam com os padrões: aparência idêntica à atual. Sem cópia de dados. `Down` remove
as 4 colunas.

## Entidade `Agent` (Domain)

Propriedades: `WidgetColor` (`string?`), `WidgetAvatarStyle` (`AgentWidgetAvatarStyle`, enum
`Large = 1, Small = 2, Round = 3`), `WidgetAllowClose` (`bool`), `WidgetGreeting` (`string?`).

## DTOs

- `AgentInfo` / `AgentInsertInfo`: `widgetColor`, `widgetAvatarStyle` (int), `widgetAllowClose`,
  `widgetGreeting`.
- `AgentChatConfigInfo` (público): `color` (sempre preenchida), `avatarStyle` (`"large"` | `"small"`
  | `"round"`), `allowClose`, `greeting` (sempre preenchida).

## Validação (`AgentInsertInfoValidator`)

| Campo | Regra | Mensagem |
|---|---|---|
| `widgetColor` | nulo/vazio ou `^#[0-9A-Fa-f]{6}$` | "Cor inválida. Use o formato #RRGGBB." |
| `widgetAvatarStyle` | 1, 2 ou 3 | "Estilo do avatar inválido." |
| `widgetGreeting` | nulo ou ≤ 120 caracteres após `Trim` | "A mensagem do balão deve ter até 120 caracteres." |

Vazio em cor ou mensagem grava `null` (volta ao padrão). A cor é gravada em minúsculas.

## Estado no navegador do visitante

`sessionStorage['avabot:closed:{slug}'] = '1'` quando o visitante fecha o agente (só com
`allowClose`). Vale até o fim da sessão do navegador.
