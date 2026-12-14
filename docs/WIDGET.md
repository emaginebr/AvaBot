# Widget do chat (`widget.js`)

> Como o agente é instalado num site pelo `widget.js` e como a aparência dele é definida no painel
> (feature 039).

**Created:** 2026-12-12
**Last Updated:** 2026-12-14

---

O widget é o avatar flutuante com balão e janela de conversa que aparece no site do cliente. Ele é
servido pelo frontend como `widget.js` (entrada em `frontend/src/widget/entry.tsx`) e usa o mesmo
WebSocket do chat do site (`/ws/chat`, com `channel=widget`; veja [TOKEN_USAGE.md](TOKEN_USAGE.md)).

Desde a feature 039, **toda a aparência vem do painel**. O código colado no site só identifica o
agente; cor, estilo do avatar, botão de fechar, mensagem do balão e imagem são lidos das configurações
salvas no agente.

---

## Aparência e instalação

### Código de instalação

A página **Agentes > Aparência** do painel (`/admin/appearance`), logo abaixo de Configurações, tem
a caixa **"Instalar no seu site"** e o botão **"Copiar"**. A aparência salva ali vale também para o
chat de teste do painel. O código é uma única tag:

```html
<script src="https://avabot.net/widget.js" data-agent="SLUG" async></script>
```

- `data-agent` é o slug do agente. É a única informação do código; ele não guarda nada além disso.
- O `widget.js` se inicializa sozinho lendo `document.currentScript.dataset.agent`.
- Os endereços da API saem da **origem do próprio script**: `new URL(src).origin + '/api'` para o REST
  e `wss://<origem>` para o WebSocket. Por isso o mesmo código funciona em homologação trocando só o
  host (`https://homolog.avabot.net/widget.js`), sem configuração extra.
- O código deve ser colado no HTML do site, de preferência antes de `</body>`.

### Opções de aparência no painel

Ficam na mesma seção, editáveis por quem pode editar o agente (os demais membros veem os campos
desabilitados). Uma **prévia** ao lado mostra o avatar, o balão, o × e a janela de conversa na cor
escolhida, atualizada a cada mudança e sem salvar. A gravação usa o botão **Salvar** do formulário
(`PUT agents/{id}`).

| Opção | Valores | Padrão |
|---|---|---|
| **Cor do chat** | qualquer cor `#RRGGBB` (seletor, campo de texto e 6 sugestões: `#3668fc`, `#16a34a`, `#0f766e`, `#7c3aed`, `#9f1239`, `#1f2937`) e "Restaurar padrão" | `#3668fc` (o azul anterior) |
| **Estilo do avatar** | **Grande** (ilustração de 220 px; 110 px no celular), **Pequeno** (120 px; 80 px no celular), **Redondo** (botão circular de 64 px com a imagem recortada e borda na cor do chat) | Grande |
| **Permitir que o visitante feche o agente** | ligado / desligado. Ligado, mostra um × (`aria-label="Fechar assistente"`) no canto do avatar | desligado |
| **Mensagem do balão** | texto livre, sem HTML, até 120 caracteres | "Olá! Como posso ajudar?" |
| **Imagem** | galeria com as 8 imagens prontas (Ava, Bia, Lia, Zoe, Leo, Kai, Davi e Gui) ou imagem própria | regra de plano atual (`customBranding`) |

- Cor, estilo, fechar e mensagem são liberados em **todos os planos**. Nome e imagem continuam
  seguindo a regra de personalização do plano (veja [PLANS.md](PLANS.md)).
- O texto sobre a cor é escolhido sozinho para ficar legível: branco se o contraste com branco for
  de pelo menos 4,5:1, senão `#111827` (`frontend/src/utils/widgetColor.ts`). As variações de hover e
  fundo claro saem de `color-mix()` sobre a cor escolhida, nas variáveis CSS `--ava-primary`,
  `--ava-on-primary` e `--ava-primary-soft`.
- Cor ou mensagem deixadas em branco voltam ao padrão (gravadas como `null`).
- A página de chat própria (`/chat/{slug}`) também usa a cor do agente; estilo do avatar e × não se
  aplicam a ela.

### Validação

Feita no `AgentInsertInfoValidator`:

| Campo | Regra | Mensagem |
|---|---|---|
| `widgetColor` | vazio ou `^#[0-9A-Fa-f]{6}$` | "Cor inválida. Use o formato #RRGGBB." |
| `widgetAvatarStyle` | 1, 2 ou 3 | "Estilo do avatar inválido." |
| `widgetGreeting` | vazio ou até 120 caracteres após `Trim` | "A mensagem do balão deve ter até 120 caracteres." |

A cor é gravada em minúsculas. Campos ausentes no corpo do `PUT` mantêm o valor salvo, para que
clientes antigos (como o MCP) não apaguem a aparência.

---

## Entrega da aparência ao widget

O widget busca a aparência na rota anônima já existente `GET agents/{slug}/chat-config`, que passou a
devolver, com os padrões já aplicados:

| Campo | Conteúdo |
|---|---|
| `color` | cor `#RRGGBB` (sempre preenchida) |
| `avatarStyle` | `"large"`, `"small"` ou `"round"` |
| `allowClose` | `true` / `false` |
| `greeting` | mensagem do balão (sempre preenchida) |

Os campos que já existiam (nome efetivo, `imageUrl` e coleta de dados) continuam iguais. A rota só
expõe dados de exibição.

- A resposta de sucesso vem com `Cache-Control: public, max-age=60`. Depois de salvar no painel, os
  sites mostram a aparência nova em **até cerca de 1 minuto** (o requisito é até 5 minutos), sem mexer
  no código do site.
- Agente suspenso ou congelado: a resposta continua a de antes (`sucesso: false`), sem campos de
  aparência e sem cache.

```mermaid
sequenceDiagram
    participant Site as Site do cliente
    participant JS as widget.js
    participant API as API AvaBot
    participant WS as WebSocket /ws/chat

    Site->>JS: <script src=".../widget.js" data-agent="SLUG" async>
    JS->>JS: lê data-agent e deriva /api e wss:// da origem do script
    JS->>API: GET agents/{slug}/chat-config
    API-->>JS: color, avatarStyle, allowClose, greeting, imageUrl (cache 60 s)
    JS->>Site: monta avatar, balão e × com a aparência do painel
    Site->>JS: visitante abre a conversa
    JS->>WS: conexão com channel=widget
```

---

## Fechar o agente

Com **Permitir que o visitante feche o agente** ligado, o × fecha avatar, balão e janela de conversa
só na página atual. Nada é gravado no navegador: recarregar a página ou navegar para outra mostra
o agente outra vez.

---

## Compatibilidade com `Avabot.init`

Sites que já usam o código antigo continuam funcionando, com a aparência do painel:

```html
<script src="https://avabot.net/widget.js"></script>
<script>
  Avabot.init({ slug: 'SLUG' })
</script>
```

- `window.Avabot.init(options)` continua existindo, mas lê **só** `slug`, `apiUrl` e `wsUrl`.
- `greeting`, `color`, `agentAvatar` e `avatarImage` passados no HTML são **ignorados**: vale o que
  está salvo no painel.
- **Uma instância por página**: se `#avabot-widget-host` já existe (código colado duas vezes, ou
  código novo e antigo na mesma página), a segunda inicialização é ignorada. `Avabot.destroy()` remove
  o host e libera a trava.

Para novos sites, use sempre o código da caixa "Instalar no seu site".

---

## Limites e proteção

Limites do canal público (feature 040). Recusas não chamam a IA e não consomem tokens.

Desde a feature 041, cada agente pode ter valor próprio para os limites de ritmo. O dono ajusta os
valores no painel, na página **Segurança** (`/admin/security`). Sem valor próprio, o agente usa o
padrão da seção `ChatLimits` do `appsettings`. Os limites não podem ser desligados: só aceitam
inteiros dentro da faixa.

| Limite | Padrão | Faixa por agente |
|---|---|---|
| Perguntas por minuto, por conversa | 10 | 1 a 60 |
| Perguntas por conversa | 100 | 10 a 1.000 |
| Conversas novas por hora, da mesma origem | 20 | 1 a 500 |
| Conexões ao mesmo tempo, da mesma origem | 5 (a seguinte recebe `429` antes do upgrade) | 1 a 50 |
| Mensagens por minuto, por contato (Telegram e WhatsApp) | 10 | 1 a 60 |
| Tamanho da pergunta | 2.000 caracteres (o campo usa `maxLength` e mostra o contador a partir de 1.800) | global, não muda por agente |

- Todos os limites valem por agente: o uso de um agente não consome o limite de outro. As conexões ao
  mesmo tempo passaram a ser contadas por agente e origem, e não só por origem.
- Um valor alterado vale na ação seguinte, e a contagem da janela (1 minuto ou 1 hora) recomeça do
  zero. O total de perguntas por conversa não recomeça, porque é contado pelas mensagens gravadas.
- Toda alteração fica registrada na tabela `avabot_agent_security_changes`.
- API: `GET/PUT agents/{id}/chat-protection` traz `limits` na resposta. O `PUT` recebe o estado
  completo, com `null` para "padrão", nos campos `dailyCapPercent`, `questionsPerMinute`,
  `questionsPerSession`, `sessionsPerHourPerOrigin`, `connectionsPerOrigin` e
  `messagesPerMinutePerContact`. Só o dono altera.
- MCP: `obter_agente` traz o campo `chatLimits`, só para leitura.

### Mensagem `refused`

Quando uma pergunta é recusada, o servidor envia uma mensagem e **não fecha a conexão**:

```json
{ "type": "refused", "reason": "rate", "message": "Você enviou muitas perguntas seguidas. Aguarde um minuto e tente de novo." }
```

- `reason`: `rate`, `session_total`, `size`, `daily_cap`, `balance`, `sessions_per_origin` ou
  `connections`.
- O widget mostra `message` como aviso do sistema no fim da conversa, sem bolha da IA.
- Com `session_total`, `daily_cap` e `sessions_per_origin`, o envio fica bloqueado e o campo mostra o
  texto do aviso. Nos demais motivos, o campo continua liberado.

### Retomada de sessão

- Para retomar uma conversa, a URL do WebSocket precisa levar o `resumeToken`:
  `/ws/chat/{slug}?channel=widget&sessionId={id}&resumeToken={guid}`. Sem o token, com token errado,
  de outro agente ou com a sessão encerrada, a resposta é `404`.
- Só uma conexão por sessão: abrir a mesma conversa em outra aba fecha a anterior com o código
  `1008`. A aba antiga mostra "Esta conversa foi aberta em outra aba." e não reconecta sozinha.

Os padrões ficam na seção `ChatLimits` do `appsettings`. Agentes sem valor próprio seguem o padrão,
inclusive quando ele muda; agentes com valor próprio não mudam.

---

## Banco de dados

Migração **`AddAgentWidgetAppearance`**: 4 colunas novas em `avabot_agents`, sem tabela nova e sem
cópia de dados. Agentes existentes ficam com os padrões, isto é, com a aparência de antes. O `Down`
remove as 4 colunas.

| Coluna | Tipo | Nulo | Padrão | Regra |
|---|---|---|---|---|
| `widget_color` | `varchar(7)` | sim | `null` (= `#3668fc`) | `#RRGGBB` |
| `widget_avatar_style` | `smallint` | não | `1` | `1` grande, `2` pequeno, `3` redondo (enum `AgentWidgetAvatarStyle`) |
| `widget_allow_close` | `boolean` | não | `false` | — |
| `widget_greeting` | `varchar(120)` | sim | `null` (= "Olá! Como posso ajudar?") | sem HTML, até 120 caracteres |

Nos DTOs, `AgentInfo` / `AgentInsertInfo` trazem `widgetColor`, `widgetAvatarStyle` (int),
`widgetAllowClose` e `widgetGreeting`; o público `AgentChatConfigInfo` traz `color`, `avatarStyle`,
`allowClose` e `greeting`.

---

## Página de teste

`frontend/public/widget-test.html` é uma página de teste manual, sem dados reais, publicada junto com
o frontend (por exemplo, `https://homolog.avabot.net/widget-test.html`). Ela tem dois blocos
comentados, para ligar um de cada vez:

- o código novo: `<script src="/widget.js" data-agent="ava" async></script>`;
- o código antigo: `Avabot.init({ slug: 'ava', greeting: 'antigo', color: '#ff0000' })`, que deve
  aparecer com a aparência do painel, e não com o vermelho nem com a mensagem "antigo".

Serve para validar a instalação nova e a compatibilidade em homologação.
