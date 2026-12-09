# Design: troca de plano com crédito proporcional e downgrade no fim do período

Feature 035, tarefa T001. Para o `frontend-react-developer` (T013, T017, T019 a T022).

- **Fonte dos textos e das regras**: [`../spec.md`](../spec.md) (US2, US3 e US4) e
  [`../contracts/ui.md`](../contracts/ui.md). Quando este documento repete um texto do contrato, o texto
  é o mesmo. Os textos marcados com **(novo)** não estão no contrato. São propostas do design para os
  estados que o contrato não cobre.
- **Mockup**: [`plan-change.html`](plan-change.html). Ele usa o Tailwind 4 pelo CDN com o mesmo `@theme`
  de `frontend/src/index.css`, então as classes valem direto no código.
- **Direção visual**: o *painel editorial-flat* da feature 032 ([`../../032-asaas-payments/design/plan-wizard/spec.md`](../../032-asaas-payments/design/plan-wizard/spec.md)).
  Cartões brancos `rounded-2xl`, borda `gray-200` e `shadow-card`. Títulos em `font-brand`, texto em
  `font-ui` e valores em `font-ui-mono tabular-nums`. O acento é `ava-*`, e os estados usam
  `ok`/`warn`/`err` (+ `-bg`).
- **Nenhum token novo.** Só aparecem cores, fontes e sombras do `@theme` e os valores literais que o
  kit já usa (`#075a3f`, `#8a1a12`, `#b6e3cf`, `#f3d79b`, `#6b3f00`).
- **Nenhum componente novo no kit.** Tudo sai de `StatusBadge`, `Alert`, `Card`/`CardHeader`/`CardFooter`,
  `Button`, `Checkbox`, `Stepper`, `OrderSummary`, `PlanChangeSummary` e `DataTable`.

Exemplos usados neste documento e no mockup (hoje: 09/12/2026):

| Caso | Plano atual | Destino | Números |
|---|---|---|---|
| Upgrade | Pro mensal, pago em 29/11/2026 (R$ 199,00), vence 29/12/2026 | Business mensal R$ 399,00 | crédito R$ 132,66 (20 de 30 dias), total R$ 266,34, próximas R$ 399,00 a partir de 08/01/2027 |
| Troca para anual | Pro mensal (o mesmo acima) | Pro anual R$ 1.910,40 | crédito R$ 132,66, total R$ 1.777,74 |
| Mínimo | Pro anual pago (R$ 1.910,40), 340 de 360 dias restantes | Business mensal R$ 399,00 | crédito R$ 1.804,26, total R$ 5,00 |
| Downgrade | Business mensal, vence 29/12/2026 | Pro mensal R$ 199,00 | perde WhatsApp e MCP; tokens 3.000.000 → 1.000.000 |
| Troca para mensal | Business anual, vence 15/03/2027 | Business mensal R$ 399,00 | não perde recursos |
| Cancelar plano pago | Business mensal, vence 29/12/2026 | Gratuito | perde todos os recursos |

---

## 1. Decisões

| # | Decisão | Motivo |
|---|---|---|
| D1 | O tipo de troca (`changeKind`) aparece como `StatusBadge`, com o **mesmo tom e o mesmo ícone do histórico de compras**. Upgrade: `ok`/`up`. Downgrade: `warn`/`down`. Trocas de ciclo: `refresh`. | Quem vê "Upgrade" no wizard vê o mesmo selo na compra depois. O selo sempre tem ícone e texto, nunca só cor. |
| D2 | O tom indica a consequência. Cobrança agora com ganho: `ok`. Perda de recursos ou efeito adiado: `warn`. Cancelamento: `err`. Plano atual: `info`. | A cor reforça o texto. Ela não substitui o texto. |
| D3 | No passo 1, um bloco **"O que acontece"** junta o selo e o texto do caso. Ele fica logo abaixo de "Plano escolhido" e acima de "O que muda", tem `aria-live="polite"` e muda quando o ciclo muda. | A pessoa lê o tipo de troca antes de ver os recursos e o valor. |
| D4 | Para `downgrade`, `to_monthly` e `cancel`, o wizard tem **2 passos**: "Plano e ciclo" e "Confirmar troca" (ou "Cancelar plano"). Pagador, Forma e Pagamento não aparecem. | Esses casos não têm cobrança agora. O tipo vem da prévia, que já existe no passo 1, então a contagem de passos não muda no meio do fluxo. A regra D3 da 032 continua valendo. |
| D5 | O `OrderSummary` continua na coluna lateral. Nos casos com cobrança, o título é "Resumo do pedido", o total se chama "Total a pagar" e o crédito é uma linha com o valor negativo em `text-ok`. Nos casos sem cobrança, o título é "Resumo da troca", o total se chama "Cobrança agora" e mostra R$ 0,00, e o aviso de privacidade do Asaas some. | O valor fica sempre visível. Num downgrade, o "R$ 0,00" responde de cara à pergunta "vou pagar algo agora?". |
| D6 | A grade de linhas do `OrderSummary` passa de `grid-cols-[auto_minmax(0,1fr)]` para `grid-cols-[minmax(0,1fr)_auto]`. | O rótulo "Crédito do plano atual (20 de 30 dias não usados)" precisa quebrar linha na coluna de 340 px. O valor não pode quebrar. |
| D7 | Na `PlanPage`, os botões "Agendar troca" (downgrade e anual → mensal) e "Cancelar assinatura" passam a **abrir o wizard** (`checkoutUrl` com `plano` e `ciclo`), como "Assinar e pagar". A `InlineConfirm` da página fica só para "Escolher", a troca imediata sem assinatura. | O contrato pede o selo, "Você vai perder" e "Agendar troca para {data}" no wizard. Um caminho só evita textos divergentes. |
| D8 | "Muda para {plano} em {data}" e "Pagamento confirmado…" ficam no `SubscriptionCard` da `PlanPage`, no lugar do `Alert` de agendamento que já existe. "Desfazer" é a ação (`action`) do `Alert`. | O aviso já existe nesse lugar. A mudança só troca o texto e acrescenta a ação. |
| D9 | No histórico, o crédito fica numa segunda linha da célula "Valor", em `text-[12px] text-ink-3`. | Mostra o crédito sem criar uma coluna que ficaria vazia em quase todas as linhas. |
| D10 | O texto do upgrade **sem crédito** (`prorationCredit === 0`: vindo do Gratuito, conta congelada ou plano sem pagamento) não fala em desconto. A linha do crédito também não aparece. | O contrato diz "com desconto do que resta do plano atual", o que seria falso quando o crédito é zero (US2, cenário 4). |

---

## 2. Os seis casos

### 2.1 Selo (`StatusBadge`)

| `changeKind` | Rótulo | `tone` | `icon` | Botão final |
|---|---|---|---|---|
| `upgrade` | **Upgrade** | `ok` | `up` | fluxo de pagamento atual (passos 2 a 4) |
| `to_annual` | **Troca para anual** | `ok` | `refresh` | fluxo de pagamento atual |
| `downgrade` | **Downgrade** | `warn` | `down` | "Agendar troca para {data}" (`primary`) |
| `to_monthly` | **Troca para mensal** | `warn` | `refresh` | "Agendar troca para {data}" (`primary`) |
| `cancel` | **Cancelar plano pago** | `err` | `x` | "Cancelar plano" (`danger`) |
| `current` | **Plano atual** | `info` | `check` | nenhum ("Continuar" desabilitado) |

Sugestão: guardar um mapa `CHANGE_KIND_BADGES` em `planFormat.ts`, no mesmo formato do `TYPE_BADGES` de
`PurchaseHistoryTable.tsx`. O selo aparece em três lugares:

1. No bloco "O que acontece" do passo 1 (§3.2).
2. No cabeçalho do `OrderSummary` completo, à direita do título.
3. No `OrderSummary` compacto, no início do item recolhido: "Upgrade · Business · mensal".

Na linha recolhida o tipo vai **em texto**, sem o selo, porque falta espaço.

### 2.2 Texto do caso (bloco "O que acontece")

`{plano}` e `{atual}` são os nomes. `{data}` e `{vencimento}` usam `formatDateOnly`, e os valores usam
`formatBrl`.

| `changeKind` | Texto |
|---|---|
| `upgrade` (crédito > 0) | "Cobrança agora, com desconto do que resta do plano atual. O Business começa assim que o pagamento for confirmado." |
| `upgrade` (crédito = 0) **(novo, D10)** | "Cobrança agora. O Business começa assim que o pagamento for confirmado." |
| `to_annual` | "Cobrança agora, com desconto do que resta do plano atual. O Pro anual começa assim que o pagamento for confirmado." (sem crédito: "Cobrança agora. O Pro anual começa assim que o pagamento for confirmado.") |
| `downgrade` | "Sem cobrança agora. Seu plano continua Business até 29/12/2026. Depois, a cobrança do Pro (R$ 199,00) é gerada e ele passa a valer quando for pago." |
| `to_monthly` | "Sem cobrança agora. Seu plano continua Business anual até 15/03/2027. Depois, a cobrança do Business mensal (R$ 399,00) é gerada e ele passa a valer quando for pago." |
| `cancel` | "Seu plano continua Business até 29/12/2026. Depois, o agente passa ao Gratuito." |
| `current` **(novo)** | "Este já é o plano e o ciclo do agente. Escolha outro plano ou outro ciclo para continuar." |

Sob o texto vem uma linha de fatos em `text-[12.5px]`, como uma `dl` em linha:

| Caso | Fatos |
|---|---|
| `upgrade`, `to_annual` | "Cobrança agora" **R$ 266,34** · "Vale a partir de" **Confirmação do pagamento** |
| `downgrade`, `to_monthly` | "Cobrança agora" **R$ 0,00** · "Vale a partir de" **29/12/2026** · "Próxima cobrança" **R$ 199,00** |
| `cancel` | "Cobrança agora" **R$ 0,00** · "Vale a partir de" **29/12/2026** |
| `current` | sem fatos |

### 2.3 "Você vai perder" (downgrade e troca para mensal)

Texto do contrato: "Você vai perder: {recursos}. Os tokens restantes do plano atual expiram na troca."

- `{recursos}`: `lostFeatures` com os rótulos de `PLAN_FEATURE_LABELS`, juntados com
  `new Intl.ListFormat('pt-BR', { type: 'conjunction' })`. Ex.: "WhatsApp e MCP".
- Sem recursos perdidos (`to_monthly`, ou um downgrade que só perde tokens), aparece só a frase dos
  tokens: "Os tokens restantes do plano atual expiram na troca."
- Visual: o mesmo bloco de perda do `PlanChangeSummary`, com
  `rounded-xl border border-err-line bg-err-bg px-3.5 py-3 text-[13px] text-[#8a1a12]` e o ícone
  `alert`. "Você vai perder:" vai em `font-semibold`. Quando a única perda são os tokens, o bloco usa o
  tom `warn` (`Alert tone="warn"`), porque não desliga nenhum recurso.

---

## 3. Wizard: passo 1 "Plano e ciclo" (`CheckoutPlanStep`)

### 3.1 Estrutura (de cima para baixo)

1. Os alertas que já existem (agente novo, erro de confirmação, pagamento indisponível).
   **Pagamento indisponível** só bloqueia os casos com cobrança. Num `downgrade`, `to_monthly` ou
   `cancel`, o `Alert tone="warn"` não aparece e "Continuar" fica livre.
2. "Plano escolhido": a caixa `border-ava-500 bg-ava-50` atual, sem mudanças.
3. **"O que acontece"** (novo, D3).
4. "O que muda": o `PlanChangeSummary` atual, com o `intro` por caso (§3.3).
5. O checkbox de perdas (atual) quando `lostFeatures.length > 0`.
6. Rodapé: "Cancelar" (`ghost`) e "Continuar" (`primary`, `lg`).

### 3.2 Bloco "O que acontece"

```
<section aria-labelledby="checkout-tipo-titulo" aria-live="polite"
         class="rounded-xl border border-gray-200 bg-white p-3.5">
  <div class="flex flex-wrap items-center gap-2">
    <h3 id="checkout-tipo-titulo" class="m-0 text-sm font-semibold text-ink">O que acontece</h3>
    <StatusBadge … />
  </div>
  <p class="m-0 mt-1.5 text-[13px] text-ink-2">{texto do caso}</p>
  <dl class="m-0 mt-2.5 flex flex-wrap gap-x-5 gap-y-1 text-[12.5px]">
    <div class="flex gap-1.5"><dt class="text-ink-3">Cobrança agora</dt>
      <dd class="m-0 font-ui-mono font-medium tabular-nums text-ink">R$ 266,34</dd></div>
    …
  </dl>
</section>
```

- Tom da borda: `border-gray-200` em todos os casos. O selo carrega a cor. Assim o bloco não compete
  com a caixa azul do plano escolhido nem com o bloco vermelho de perdas.
- Carregando a prévia: o `LoadingState` que já existe ocupa "O que acontece" e "O que muda" juntos
  ("Consultando a troca…"). Erro: o mesmo `ErrorState`.
- `current`: o bloco aparece com o selo "Plano atual" e o texto (novo). "O que muda" não aparece.
  "Continuar" fica `disabled`, e o `ButtonLink` "Escolher outro plano" passa a `variant="secondary"`
  para ser a ação principal visível.

### 3.3 `intro` do `PlanChangeSummary` por caso

| Caso | `intro` |
|---|---|
| `upgrade`, `to_annual` | "A troca vale quando o pagamento for confirmado. Até lá, o plano atual continua." (o texto atual) |
| `downgrade`, `to_monthly` **(novo)** | "A troca vale quando a cobrança do Pro for paga, a partir de 29/12/2026. Até lá, o Business continua com todos os recursos e tokens." |
| `cancel` **(novo)** | "O Business continua até 29/12/2026. Depois, o agente passa ao Gratuito." |

Use `toFree={true}` no `cancel`, que mostra o aviso do nome padrão.

Rótulo do checkbox de perdas:

- Casos com cobrança e `downgrade`/`to_monthly`: o rótulo atual, "Entendi que os recursos marcados em
  vermelho serão desligados quando o pagamento for confirmado."
- `cancel` **(novo)**: "Entendi que os recursos marcados em vermelho serão desligados em 29/12/2026."

### 3.4 Stepper por caso (D4)

| Caso | Passos (`StepperStep`) |
|---|---|
| `upgrade`, `to_annual` | os 4 de hoje: Plano · Pagador · Forma de pagamento · Pagamento |
| `downgrade`, `to_monthly` | `{ id: 'plano', label: 'Plano', title: 'Plano e ciclo' }`, `{ id: 'confirmar', label: 'Confirmar', title: 'Confirmar troca' }` |
| `cancel` | `{ id: 'plano', … }`, `{ id: 'confirmar', label: 'Confirmar', title: 'Cancelar plano' }` |

`passo=confirmar` entra na lista fechada de passos de `checkoutParams.ts`. No celular, o texto fica
"Passo 2 de 2: Confirmar troca".

---

## 4. Resumo do pedido com crédito (`OrderSummary`, casos com cobrança)

### 4.1 Linhas

| Ordem | Rótulo | Valor | Quando |
|---|---|---|---|
| 1 | "Business (mensal)" | "R$ 399,00" (`numeric`) | sempre (substitui as linhas "Plano" e "Ciclo") |
| 2 | "Crédito do plano atual (20 de 30 dias não usados)" | "− R$ 132,66" (`numeric`, tom crédito) | `prorationCredit > 0` |
| 3 | "Consultoria" | (atual) | plano com consultoria |
| 4 | "Vale a partir de" | "Confirmação do pagamento" | antes da cobrança (atual) |
| 5 | "Pedido", "Forma" | (atuais) | atuais |

- Valor do crédito: `text-ok font-ui-mono tabular-nums`. O sinal é o caractere U+2212 (−), com
  `aria-hidden="true"`, seguido de um `sr-only` "menos ". O leitor de tela lê "menos R$ 132,66", e o
  sinal não depende só da cor.
- `{dias}` e `{período}` vêm de `prorationDays` e `prorationPeriodDays`. No anual, o período é 360:
  "(340 de 360 dias não usados)".
- Prop sugerida: `OrderSummaryLine.tone?: 'credit'`. Ela aplica `text-ok` ao `dd`.

### 4.2 Total

```
Total a pagar
R$ 266,34                         (font-brand text-[26px], como hoje)
As próximas cobranças serão de R$ 399,00.          (text-[12px] text-ink-3)
O valor mínimo de cobrança é R$ 5,00.              (só com minimumApplied)
```

- `OrderSummaryTotal` ganha `label?: string`, com "Total" como padrão. A assinatura usa "Total a pagar".
- `unit`: sai nos casos com crédito, porque o total é um valor único e não "por mês". A unidade vai na
  nota: no anual, "As próximas cobranças serão de R$ 1.910,40 por ano." **(novo: o contrato só mostra o
  mensal)**.
- Nota do mínimo: `Alert tone="info" icon="info"` compacto, logo abaixo do total, com
  `className="mt-2.5 px-3 py-2 text-[12px]"`. Texto: "O valor mínimo de cobrança é R$ 5,00.". Ele
  aparece só com `minimumApplied === true`.
- Sem crédito (D10): a linha 2 não aparece e a nota "As próximas cobranças…" continua.

### 4.3 Cabeçalho e versão compacta

- Completo: `flex items-start justify-between gap-2`, com o `h2` "Resumo do pedido" à esquerda e o
  `StatusBadge` do caso à direita.
- Compacto (`< lg`): `compactItem` = "Upgrade · Business · mensal". O valor à direita é o total a pagar.
  Aberto, o selo aparece no topo do conteúdo, antes das linhas.

---

## 5. Confirmação sem pagamento (passo 2 de 2)

`CheckoutPage` com `passo=confirmar` (T021). É um `Card as="section"` no lugar do passo de pagamento. O
`OrderSummary` continua na coluna lateral.

### 5.1 Downgrade e troca para mensal

| Parte | Conteúdo |
|---|---|
| `CardHeader` | `icon="clock"`, título "Confirmar troca", subtítulo **(novo)** "Nada é cobrado agora. Confira antes de agendar." |
| Bloco do caso | o mesmo "O que acontece" (§3.2), com o selo, o texto e os fatos |
| Perdas | "Você vai perder: WhatsApp e MCP. Os tokens restantes do plano atual expiram na troca." (§2.3) |
| Tokens | `dl` em `rounded-xl border border-gray-200 px-3.5 py-2.5` (o padrão do `PlanChangeSummary`): "Tokens a cada 30 dias" "3.000.000 → 1.000.000" · "Tokens comprados" **(novo)** "Continuam até a própria validade." |
| Rodapé | "Voltar" (`ghost`, volta ao passo 1, `mr-auto`) · **"Agendar troca para 29/12/2026"** (`primary`, `lg`) |

### 5.2 Cancelar plano pago

| Parte | Conteúdo |
|---|---|
| `CardHeader` | `icon="alert"`, título "Cancelar plano", subtítulo **(novo)** "Nada é cobrado agora. Confira o que será desligado." |
| Bloco do caso | "O que acontece" com o selo "Cancelar plano pago" e "Seu plano continua Business até 29/12/2026. Depois, o agente passa ao Gratuito." |
| Perdas | o bloco "Serão desligados" do `PlanChangeSummary` (lista com `x`) e o aviso do nome padrão ("O agente passará a se chamar …, com a imagem padrão.") |
| Rodapé | "Voltar" (`ghost`) · **"Cancelar plano"** (`danger`, `lg`) |

### 5.3 `OrderSummary` sem cobrança ("Resumo da troca")

| Rótulo | Downgrade | Troca para mensal | Cancelar |
|---|---|---|---|
| "Plano atual" | Business (mensal) | Business (anual) | Business (mensal) |
| "Novo plano" | Pro (mensal) | Business (mensal) | Gratuito |
| "Muda em" | 29/12/2026 | 15/03/2027 | 29/12/2026 |
| "Próxima cobrança" | R$ 199,00 em 29/12/2026 | R$ 399,00 em 15/03/2027 | (não aparece) |

Total: `label` "Cobrança agora", `amount` 0 ("R$ 0,00"). Nota: "A cobrança do Pro é gerada em
29/12/2026." **(novo)**. No cancelamento, a nota é "Não há novas cobranças." **(novo)**. O aviso de
privacidade do Asaas não aparece (prop sugerida `showPrivacy={false}`).

### 5.4 Estados do botão final

| Estado | Visual |
|---|---|
| Normal | habilitado (as perdas já foram confirmadas no passo 1) |
| Enviando | `loading` no `Button` (spinner + rótulo mantido), "Voltar" `disabled`, `Stepper disabled` |
| Erro da API | `Alert tone="err" live` acima do rodapé, com `mensagem` da API ou "Não foi possível agendar a troca." / "Não foi possível cancelar o plano." |
| Sucesso | navega para `/admin/plan` (`replace`) com o toast que já existe: "Troca agendada: o agente muda para Pro em 29/12/2026." ou "Assinatura cancelada. O plano Business vale até 29/12/2026." |

---

## 6. Página "Plano"

### 6.1 Downgrade agendado (`SubscriptionCard`, D8)

```
Alert tone="info" icon="clock"  action=<Button size="sm" variant="secondary">Desfazer</Button>
  <b class="font-semibold">Muda para Pro em 29/12/2026.</b>
  Seu plano continua Business até 29/12/2026. Depois, a cobrança do Pro (R$ 199,00) é gerada e ele
  passa a valer quando for pago.
```

- O título é o do contrato. A segunda frase é a da US3, cenário 1. Para a troca para mensal:
  "Muda para Business (mensal) em 15/03/2027.", com o ciclo entre parênteses, como o código atual faz.
- **Desfazer**: chama a regra que já existe (escolher de novo o plano atual). Não pede confirmação,
  porque é reversível e não desliga nada. O botão mostra `loading` durante o envio.
  - Sucesso: o aviso some, o foco vai para o título do `SubscriptionCard` (`tabIndex={-1}`) e aparece o
    toast **(novo)** "Troca desfeita. O agente continua no Business.".
  - Erro: toast.error "Não foi possível desfazer a troca." **(novo)**, ou a `mensagem` da API.
  - Para quem não é dono (`canChange === false`), o aviso aparece sem a ação.
  - `aria-describedby` do botão aponta para o texto do aviso, para que "Desfazer" tenha contexto.

### 6.2 Renovação paga aguardando (`pendingApplyAt`, T017)

```
Alert tone="ok" icon="check"
  Pagamento confirmado. O Pro passa a valer em 29/12/2026.
```

Sem ação. Substitui o aviso do §6.1 quando o pagamento do plano menor é confirmado antes do vencimento.

### 6.3 `PlanCard`

Sem mudanças visuais. Os botões de downgrade e cancelamento abrem o wizard (D7). O cartão do plano em
uso no mesmo ciclo continua com "Plano em uso". Esse é o equivalente, na página, ao caso `current` do
wizard.

---

## 7. Histórico de compras (`PurchaseHistoryTable`)

Coluna "Valor" (`align: 'right'`):

```
<span class="tabular-nums">R$ 266,34</span>
<span class="block text-[12px] text-ink-3 tabular-nums">crédito de R$ 132,66</span>
```

- A segunda linha aparece só com `prorationCredit > 0`. O texto é minúsculo, como no contrato.
- O `nowrap` da coluna continua. As duas linhas são curtas.
- `scheduledApplyAt` preenchido: o selo de pagamento usa `tone="ok"` e `icon="check"`, com o rótulo
  "Paga, vale a partir de 29/12/2026" (`contracts/api.md`).
- No celular (cartões do `DataTable`), a mesma pilha aparece sob o rótulo "Valor".

---

## 8. Pacotes de tokens (US1)

Não há mudança visual. O seletor mostra os itens de `tokenPacks` (2, 5 e 10 milhões) no layout atual
(T010).

---

## 9. Acessibilidade

- **Contraste** (calculado em WCAG 2.x): `text-ok` #0b7a55 dá 5,34:1 sobre branco e 4,77:1 sobre
  `ok-bg`. `text-warn` #9a5b00 sobre `warn-bg` dá 4,97:1. `text-err` #b42318 sobre `err-bg` dá 5,75:1.
  `text-ava-700` sobre `ava-50` dá 7,41:1, e `text-ink-3` #5d6683 sobre branco dá 5,69:1. Tudo fica
  acima de 4,5:1.
- **Nunca só cor**: o selo tem ícone e texto, e o crédito tem o sinal "−" e o `sr-only` "menos". As
  perdas têm o ícone `x` e o título "Você vai perder"/"Serão desligados".
- **Anúncios**: "O que acontece" é `aria-live="polite"`, então a mudança de ciclo anuncia o novo caso. O
  erro do envio é `Alert live` (`role="alert"`).
- **Foco**: o título do passo recebe o foco ao trocar de passo (`titleFocusable`, como hoje). Depois de
  "Desfazer", o foco vai para o título do `SubscriptionCard`. O anel é
  `focus-visible:outline-2 outline-offset-2 outline-ava-600`, o do kit.
- **Alvos de toque**: `Button` `sm` e `lg` já têm `pointer-coarse:min-h-11` ou `min-h-11` (44 px).
- **Botão desabilitado (`current`)**: "Continuar" fica `disabled`, e o motivo está visível no texto do
  bloco "O que acontece", não só numa dica.
- **Movimento**: nada novo anima. O `animate-modal-fade` das confirmações já respeita
  `motion-reduce:animate-none`.
- **Datas e valores**: em `font-ui-mono tabular-nums` nos resumos. No texto corrido, ficam na fonte do
  texto.

---

## 10. Checklist para o frontend

- [ ] `CHANGE_KIND_BADGES` e os textos do §2.2 em `planFormat.ts` (funções com plano, datas e valores).
- [ ] Bloco "O que acontece" no `CheckoutPlanStep`, com o `intro` e o checkbox por caso.
- [ ] `OrderSummary`: grade `minmax(0,1fr)_auto`, `line.tone: 'credit'`, `total.label`, selo no
      cabeçalho, nota do mínimo e `showPrivacy`.
- [ ] `CheckoutPage`: 2 passos e `passo=confirmar` nos casos sem cobrança, e o resumo "Resumo da troca".
- [ ] `PlanPage`: "Agendar troca" e "Cancelar assinatura" abrem o wizard (D7).
- [ ] `SubscriptionCard`: "Muda para … em …" com "Desfazer", e "Pagamento confirmado…".
- [ ] `PurchaseHistoryTable`: "crédito de R$ …" e "Paga, vale a partir de …".
