# Tasks: Aparência do agente configurada no painel e código de instalação

**Input**: Design documents from `specs/039-widget-appearance-embed/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos para o backend (validação, mapeamento público e permissão), porque a rota
`chat-config` é anônima e a gravação aceita entrada do usuário. O frontend é validado com
`npm run lint` e `npm run build` (o projeto não tem suíte de testes no frontend).

**Agentes** (constitution): backend → `dotnet-developer`; testes → `qa-developer`; `frontend/` →
`frontend-react-developer`; `docs/` → `analyst`. Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 Conferir a linha de base: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/` (2764 testes), e `npm run lint` + `npm run build` em `frontend/`; anotar o resultado neste arquivo, ao lado da tarefa — linha de base: build 0 erros, 2764 testes, lint e build do frontend ok

---

## Phase 2: Foundational (bloqueia todas as histórias)

**Purpose**: guardar a aparência no agente e entregá-la pela rota pública. Sem isso nenhuma história funciona.

- [X] T002 Em `backend/AvaBot.Domain/Models/Agent.cs`, criar o enum `AgentWidgetAvatarStyle { Large = 1, Small = 2, Round = 3 }` (no mesmo arquivo ou em `backend/AvaBot.Domain/Enums/`, seguindo onde os outros enums do domínio ficam) e as propriedades `string? WidgetColor`, `AgentWidgetAvatarStyle WidgetAvatarStyle = Large`, `bool WidgetAllowClose`, `string? WidgetGreeting`
- [X] T003 Em `backend/AvaBot.Infra/Context/AvaBotContext.cs`, mapear as 4 propriedades para `widget_color varchar(7)`, `widget_avatar_style smallint not null default 1` (conversão do enum para `short`), `widget_allow_close boolean not null default false`, `widget_greeting varchar(120)`
- [X] T004 Gerar a migração `AddAgentWidgetAppearance` com `dotnet ef migrations add AddAgentWidgetAppearance --project AvaBot.Infra --startup-project AvaBot.API` (de `backend/`); conferir com `dotnet ef migrations script NeutralPaymentGatewayNames AddAgentWidgetAppearance` que só há 4 `ADD COLUMN` com os padrões do `data-model.md` e que o `Down` remove as 4 colunas
- [X] T005 [P] Em `backend/AvaBot.DTO/AgentDTOs.cs`: em `AgentInfo`, adicionar `widgetColor` (`string?`), `widgetAvatarStyle` (`int`), `widgetAllowClose` (`bool`), `widgetGreeting` (`string?`); em `AgentInsertInfo`, os mesmos campos **anuláveis** (`string?`, `int?`, `bool?`, `string?`) para que ausente signifique "manter"; em `AgentChatConfigInfo`, `color` (`string`), `avatarStyle` (`string`: `"large"`, `"small"`, `"round"`), `allowClose` (`bool`), `greeting` (`string`); todos com `[JsonPropertyName]` camelCase
- [X] T006 Criar `backend/AvaBot.Application/Services/AgentWidgetAppearance.cs` (classe estática) com as constantes `DefaultColor = "#3668fc"`, `DefaultGreeting = "Olá! Como posso ajudar?"`, `MaxGreetingLength = 120`, e os métodos `ResolveColor(string?)`, `ResolveGreeting(string?)`, `ToStyleKey(AgentWidgetAvatarStyle)` (`large`/`small`/`round`) e `Apply(Agent agent, AgentInsertInfo info)`: campo `null` mantém o valor; `widgetColor`/`widgetGreeting` vazios ou só espaços gravam `null`; cor gravada em minúsculas; mensagem com `Trim()`
- [X] T007 Em `backend/AvaBot.Application/Profiles/AgentProfile.cs`, mapear os 4 campos para `AgentInfo` (estilo como `int`) e, para `AgentChatConfigInfo`, `color`/`greeting` via `ResolveColor`/`ResolveGreeting` e `avatarStyle` via `ToStyleKey`
- [X] T008 Em `backend/AvaBot.Application/Services/AgentService.cs`, chamar `AgentWidgetAppearance.Apply(agent, info)` em `UpdateAsync` (o `PUT agents/{id}`) e aplicar os padrões em `CreateAsync` quando vierem preenchidos; sem regra de plano para estes campos

**Checkpoint**: `dotnet build AvaBot.API/AvaBot.API.csproj` sem erros.

---

## Phase 3: User Story 1 — Copiar o código de instalação no painel (P1) 🎯 MVP

**Goal**: o dono copia na edição do agente um código sem nenhuma opção, e o agente aparece no site.

**Independent Test**: copiar o código da caixa, colar numa página HTML em branco servida pelo mesmo ambiente e abrir: o agente aparece e conversa.

### Implementação

- [X] T009 [US1] Em `frontend/src/widget/entry.tsx`: (a) inicialização automática quando o script tem `data-agent` — ler `document.currentScript` no carregamento do módulo (guardar a referência antes de qualquer `await`), `slug = dataset.agent`, `apiUrl = new URL(src).origin + '/api'`, `wsUrl` = a mesma origem com `wss:`/`ws:` + `/api`; chamar `init` quando o `document.body` existir (`DOMContentLoaded` se preciso); (b) `init(options)` continua exportado para o código antigo, mas usa só `slug`, `apiUrl` e `wsUrl` e ignora `greeting`, `color`, `agentAvatar` e `avatarImage`; (c) se `#avabot-widget-host` já existir, a nova chamada não faz nada; (d) não passar mais `greeting`/`color`/`avatarImage` ao `ChatWidget` (passam a vir do `chat-config`, T015)
- [X] T010 [P] [US1] Em `frontend/src/types/agent.ts`, adicionar a `AgentInfo` e `AgentInsertInfo` os campos `widgetColor?: string | null`, `widgetAvatarStyle?: 1 | 2 | 3`, `widgetAllowClose?: boolean`, `widgetGreeting?: string | null`, e a `AgentChatConfigInfo` os campos `color: string`, `avatarStyle: 'large' | 'small' | 'round'`, `allowClose: boolean`, `greeting: string`
- [X] T011 [US1] Criar `frontend/src/components/admin/AgentAppearanceSection.tsx` com o bloco **"Instalar no seu site"** de `contracts/ui.md`: texto de instrução, caixa somente leitura monoespaçada com `<script src="${window.location.origin}/widget.js" data-agent="${agent.slug}" async></script>`, botão "Copiar" com `navigator.clipboard.writeText` → toast sonner "Código copiado"; na falha, selecionar o texto da caixa e mostrar "Selecione e copie o código". Visível para todos os membros
- [X] T012 [US1] Em `frontend/src/pages/admin/AgentFormPage.tsx`, renderizar `AgentAppearanceSection` só no modo edição (agente carregado), abaixo do `AgentForm`

**Checkpoint**: US1 funciona com a aparência padrão.

---

## Phase 4: User Story 2 — Definir a aparência no painel (P1)

**Goal**: cor, estilo do avatar, fechar e mensagem definidos no painel, com prévia, valendo nos sites sem mexer no código.

**Independent Test**: com o agente instalado, trocar cor e estilo, salvar e recarregar a página do site: a aparência nova aparece.

### Testes (backend)

- [X] T013 [P] [US2] Em `backend/AvaBot.Tests/API/Validators/AgentInsertInfoValidatorTest.cs`, casos: cor `#3668FC` e `#0f766e` válidas; `azul`, `#fff`, `#12345g` inválidas com "Cor inválida. Use o formato #RRGGBB."; cor vazia válida; estilo 1/2/3 válidos e 0/4 inválidos ("Estilo do avatar inválido."); mensagem com 120 caracteres válida e 121 inválida ("A mensagem do balão deve ter até 120 caracteres."); todos os campos nulos válidos
- [X] T014 [P] [US2] Criar `backend/AvaBot.Tests/Application/Services/AgentWidgetAppearanceTest.cs`: `Apply` com campos nulos mantém valores; vazio volta a `null`; cor em minúsculas; mensagem com `Trim`; `ResolveColor`/`ResolveGreeting` devolvem os padrões para `null`; `ToStyleKey` dos 3 valores. Em `backend/AvaBot.Tests/API/Controllers/AgentControllerTest.cs`: `chat-config` devolve `color`, `avatarStyle`, `allowClose`, `greeting` com padrões num agente sem configuração e os valores salvos num agente configurado; o JSON da rota não contém plano, dono nem e-mail; a resposta tem `Cache-Control: public, max-age=60`

### Implementação

- [X] T015 [US2] Em `backend/AvaBot.API/Validators/AgentInsertInfoValidator.cs`, adicionar as regras do `data-model.md` (cor `^#[0-9A-Fa-f]{6}$` quando não vazia; estilo em 1–3 quando informado; mensagem ≤ 120 após `Trim`) com as mensagens exatas
- [X] T016 [US2] Em `backend/AvaBot.API/Controllers/AgentController.cs`, na ação `GetChatConfig`, definir `Response.Headers.CacheControl = "public, max-age=60"` só na resposta de sucesso (o agente suspenso/congelado continua sem cache)
- [X] T017 [P] [US2] Criar `frontend/src/utils/widgetColor.ts`: `normalizeHex(value)`, `isValidHex(value)`, `relativeLuminance(hex)`, `contrastRatio(a, b)`, `onColor(hex)` (devolve `#ffffff` se o contraste com branco ≥ 4,5, senão `#111827`) e `widgetCssVars(hex)` → `{ '--ava-primary': hex, '--ava-on-primary': onColor(hex), '--ava-primary-soft': color-mix(in srgb, hex 12%, white), '--ava-primary-strong': color-mix(in srgb, hex 85%, black) }`
- [X] T018 [US2] Em `frontend/src/components/chat/ChatWidget.tsx`: a aparência passa a vir do `config` (`color`, `greeting`, `avatarStyle`, `allowClose`); as props `greeting`/`color` ficam só como valor inicial enquanto o `config` carrega (páginas internas `LandingPage` e `AbipescaPage` continuam compilando); aplicar `widgetCssVars(config.color)` no elemento raiz do widget; passar `variant` e `allowClose` ao `AvatarBubble`; implementar fechar: `onClose` grava `sessionStorage['avabot:closed:{slug}'] = '1'`, fecha a janela de conversa e deixa de renderizar avatar e balão; ao montar, se a chave existir, não renderiza nada
- [X] T019 [US2] Em `frontend/src/components/chat/AvatarBubble.tsx`: nova prop `variant: 'large' | 'small' | 'round'` (padrão `'large'`; o `compact` atual continua funcionando como `large` no celular) com os tamanhos de `contracts/ui.md` (grande 220/110 px, pequeno 120/80 px, redondo círculo 64/56 px com `object-cover object-top` e borda `var(--ava-primary)`); prop `onClose?` — quando presente, botão "×" 24 px no canto superior do avatar com `aria-label="Fechar assistente"`, que chama `onClose` sem abrir o chat (`stopPropagation`); prop `preview?: boolean` que troca `fixed` por posição relativa para a prévia do painel
- [X] T020 [US2] Trocar o azul fixo (`#3668fc` e classes `ava-*` de destaque) por `var(--ava-primary)` / `var(--ava-on-primary)` / `var(--ava-primary-soft)` em `frontend/src/components/chat/ChatWindow.tsx`, `ChatPanel.tsx`, `ChatBubble.tsx`, `MessageBubble.tsx`, `ActionButtons.tsx`, `TypingIndicator.tsx` e `UserDataForm.tsx` (cabeçalho, mensagens do visitante, botão enviar, foco, botões de ação), com fallback `#3668fc` nas variáveis para não quebrar telas que não definem a cor
- [X] T021 [US2] Em `frontend/src/pages/chat/ChatPage.tsx`, aplicar `widgetCssVars(config.color)` na raiz da página (sem estilo de avatar nem fechar)
- [X] T022 [US2] Em `frontend/src/components/admin/AgentAppearanceSection.tsx`, acrescentar o bloco **"Aparência"** de `contracts/ui.md`: cor (input `type="color"` + campo `#RRGGBB` validado com `isValidHex` + 6 sugestões + "Restaurar padrão"), três cartões de estilo, interruptor de fechar com o texto de ajuda, mensagem com contador `n/120`; o `AgentImageField` existente (mover para esta seção se hoje estiver em outro lugar da página, sem duplicar); botão "Salvar aparência" que chama `AgentService.update` (`PUT agents/{id}`) só com os 4 campos + os obrigatórios do corpo atual, toast de sucesso/erro com a mensagem da API; campos desabilitados para quem não pode editar (mesma regra que o `AgentForm` usa)
- [X] T023 [US2] No mesmo componente, o bloco **"Prévia"**: quadro que simula uma página (fundo claro com linhas cinza), `AvatarBubble` com `preview`, `variant`, mensagem, × (se ligado) e a cor (via `widgetCssVars` no quadro); botão "Abrir conversa" que mostra um cabeçalho com o nome do agente e uma mensagem do visitante na cor; atualiza a cada mudança, sem salvar
- [X] T024 [P] [US2] Conferir que `frontend/src/components/admin/AgentImagePresetPicker.tsx` lista todas as imagens do catálogo (`GET agent-image-presets`) sem limite fixo e que a grade acomoda 8 itens (ajustar colunas/rolagem se necessário)

**Checkpoint**: US1 + US2 funcionam de ponta a ponta.

---

## Phase 5: User Story 3 — Sites já instalados continuam funcionando (P2)

**Goal**: o código antigo continua carregando o agente, com a aparência do painel.

**Independent Test**: página com `Avabot.init({ slug, greeting, color, avatarImage })` mostra o agente com a aparência do painel.

- [X] T025 [US3] Criar `frontend/public/widget-test.html` (página de teste manual, sem dados reais) com dois blocos comentados: o código novo (`<script src="/widget.js" data-agent="ava" async>`) e o código antigo (`<script src="/widget.js"></script><script>Avabot.init({ slug: 'ava', greeting: 'antigo', color: '#ff0000' })</script>`), para validar US1 e US3 em homologação; garantir que o `check-provider-neutrality.mjs` continua passando
- [X] T026 [US3] Revisar `frontend/src/widget/entry.tsx` para o caso "código colado duas vezes" e "código novo + antigo na mesma página": um único `#avabot-widget-host`; `destroy()` remove o host e libera a trava

---

## Phase 6: Polish & Cross-Cutting

- [X] T027 [P] Em `backend/AvaBot.Tests.API/Controllers/AgentControllerTest.cs`: `PUT agents/{id}` com os 4 campos grava e `GET agents` (lista) devolve os valores; cor inválida → `400` com a mensagem; `GET agents/{slug}/chat-config` anônimo devolve a aparência e o header de cache; corpo sem os campos não altera a aparência salva
- [X] T028 [P] Documentar em `docs/` (agente `analyst`): nova seção "Aparência e instalação" no documento do chat/widget existente (procurar onde `widget.js`/`Avabot.init` está descrito; se não houver, criar `docs/WIDGET.md`), com o código de instalação, as opções, os padrões, a compatibilidade com `Avabot.init` e a coluna nova; atualizar `docs/base-conhecimento/05-canais-de-atendimento.md` e `06-agente-e-base-de-conhecimento.md` com o passo a passo para o cliente (copiar o código, escolher cor, estilo e fechar) e reenviar esses dois documentos à Ava de homologação pelo MCP somente se o usuário pedir
- [X] T029 Validação final: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`; `npm run lint` e `npm run build` em `frontend/`; conferir no `dist/widget.js` gerado que não sobrou referência a `greeting`/`color` vindos de `init`
- [ ] T030 Publicar em homologação **só com confirmação do usuário** (commit `fix:`, PR para `env/homolog`, `gh workflow run deploy-homolog.yml --ref env/homolog -f ref=env/homolog`) e rodar os 16 cenários de `quickstart.md`

---

## Dependencies & Execution Order

- **Setup (T001)** → **Foundational (T002–T008)** → histórias.
- **US1 (T009–T012)** depende só da Foundational; entrega o código de instalação com a aparência padrão.
- **US2 (T013–T024)** depende da Foundational; T018 depende de T017 e T019; T022/T023 dependem de T011, T017 e T019.
- **US3 (T025–T026)** depende de T009.
- **Polish** depois das histórias; T030 por último e com confirmação.

### Parallel Opportunities

- T005 em paralelo com T002–T004 (arquivos diferentes; coordenar o build no fim).
- T010 em paralelo com T009.
- T013 e T014 (testes) em paralelo com T017 e T024.
- Backend (T015–T016) em paralelo com o frontend (T017–T024).
- T027 e T028 em paralelo.

```text
# Exemplo US2
dotnet-developer:          T015, T016
qa-developer:              T013, T014
frontend-react-developer:  T017 → T019 → T018 → T020 → T021 → T022 → T023; T024
```

## Implementation Strategy

1. **MVP**: Foundational + US1 — o painel mostra o código, e o site já usa a aparência padrão vinda do servidor.
2. **US2**: opções, prévia e cor em todo o chat.
3. **US3**: garantia de compatibilidade e página de teste.
4. Polish, validação e homologação.
