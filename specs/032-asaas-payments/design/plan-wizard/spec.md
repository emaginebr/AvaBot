# Design: checkout em página (wizard) para planos e tokens

Feature 032 (pagamentos pelo Asaas). Este documento substitui **só o formato** do `PaymentDialog` e dos
diálogos ligados a ele. Textos, regras de negócio, privacidade do cartão e estados continuam os de
[`contracts/ui.md`](../../contracts/ui.md); onde este documento repete um texto, ele é o mesmo do contrato.

- **Pedido**: "Altere a tela do plano para funcionar como um wizard, não deve abrir as páginas de
  pagamento como modal."
- **Direção visual**: *painel editorial-flat* do AvaBot, a mesma da `PlanPage`: cartões brancos
  `rounded-2xl` com borda `gray-200` sobre o fundo branco do painel, títulos em `font-brand` (Bricolage Grotesque), texto em `font-ui`
  (Geist), números em `font-ui-mono`, acento azul `ava-*`. Nenhuma cor, fonte ou sombra nova.
- **Stack**: React 19 + Vite 8 + Tailwind 4 (`@theme` em `frontend/src/index.css`), kit próprio em
  `frontend/src/components/admin/ui`. Não há shadcn neste projeto; os componentes novos seguem o kit.
- **Mockups**: [`checkout-wizard.html`](checkout-wizard.html) (passos do wizard, desktop e celular) e
  [`plan-page.html`](plan-page.html) (página de plano com os pontos de entrada e as confirmações inline).
  Os mockups usam o Tailwind 4 pelo CDN com o mesmo `@theme`, então as classes valem para o código.

---

## 1. Decisões

| # | Decisão | Motivo |
|---|---------|--------|
| D1 | Rota própria `/admin/plan/checkout`, com o estado mínimo na URL. | Sem modal; o "Voltar" do navegador funciona; recarregar a página não perde o pagamento gerado. |
| D2 | A confirmação de perda de recursos sai da `PlanPage` e vai para o passo 1 do wizard, inline, com checkbox. | Um clique em "Assinar e pagar" já leva ao wizard; não há confirmação antes de navegar. |
| D3 | Quatro passos fixos ("Passo X de 4"). O passo "Pagador" é marcado como concluído e pulado quando a conta já tem CPF/CNPJ. | A contagem não muda no meio do fluxo. |
| D4 | Forma de pagamento como **cartões de rádio** (não abas). | É uma escolha de formulário, não navegação. O motivo de uma forma indisponível fica visível, e não só na dica. |
| D5 | Depois que a cobrança é gerada, os passos 1 a 3 ficam **travados** (concluídos, sem clique). A URL passa a ser `?compra=<id>` (`replace`). | A cobrança já existe no Asaas. Para mudar algo, o caminho é "Cancelar pagamento" e começar de novo. |
| D6 | Resumo do pedido numa coluna lateral fixa (`lg:sticky`) no desktop e num `<details>` recolhível acima do passo no celular. | O valor fica sempre visível sem ocupar a tela pequena. |
| D7 | "Trocar cartão" vira a página `/admin/plan/cartao` (um passo, sem stepper). | Reaproveita `CreditCardForm` e o layout do checkout (coluna + resumo). |
| D8 | "Agendar troca", "Escolher" (troca imediata), "Cancelar assinatura" e "Cancelar pagamento" viram **confirmação inline** (`InlineConfirm`), que expande no próprio cartão. | Nenhum `ConfirmDialog` nos fluxos de pagamento e plano. |
| D9 | No histórico, "Ver PIX"/"Ver boleto" e "Cancelar" levam ao wizard no passo 4. "Cancelar" abre a confirmação inline já expandida (`acao=cancelar`). | O cancelamento acontece onde a cobrança aparece por inteiro. |
| D10 | Os parâmetros antigos `/admin/plan?agente=&assinar=&ciclo=` (criação de agente) redirecionam para o checkout (`replace`). | Mantém links e o fluxo da `AgentFormPage` funcionando. |

---

## 2. Rotas e parâmetros

### 2.1 `/admin/plan/checkout`

Nova rota dentro de `<AdminLayout>`, ao lado de `/admin/plan` em `App.tsx`. Os nomes dos parâmetros
seguem os que já existem em `planFormat.ts` (`agente`, `ciclo`), em pt-BR.

| Parâmetro | Valores | Obrigatório | Uso |
|-----------|---------|-------------|-----|
| `tipo` | `assinatura` \| `tokens` | sim, exceto com `compra` | Modo do wizard. |
| `agente` | id numérico | sim | Agente da compra (ver §2.4). |
| `plano` | `planKey` (ex.: `business`) | com `tipo=assinatura` | Plano de destino. Não pode ser `free`. |
| `ciclo` | `monthly` \| `annual` | com `tipo=assinatura` (padrão `monthly`) | Ciclo de cobrança. |
| `tokens` | inteiro (ex.: `5000000`) | com `tipo=tokens` | Pacote escolhido. |
| `compra` | `purchaseId` | não | Retoma uma compra existente direto no passo 4 (`tipo`, `plano`, `ciclo` e `tokens` passam a ser só informativos, ver §5.5). |
| `acao` | `cancelar` | não, só com `compra` | Abre o passo 4 com a confirmação de "Cancelar pagamento" expandida. |
| `passo` | `plano` \| `pacote` \| `pagador` \| `forma` | não | Passo atual (sem `compra`). Atualizado com `push`, então o "Voltar" do navegador volta um passo. |
| `origem` | `plano` \| `ia` \| `compras` \| `agente-novo` | não (padrão `plano`) | Destino de "Voltar" e "Concluir". Lista fechada; nunca uma URL livre. |

Constantes novas sugeridas em `planFormat.ts` (ou `checkoutParams.ts`): `CHECKOUT_PATH`,
`CHECKOUT_PARAM_TYPE = 'tipo'`, `CHECKOUT_PARAM_PLAN = 'plano'`, `CHECKOUT_PARAM_TOKENS = 'tokens'`,
`CHECKOUT_PARAM_PURCHASE = 'compra'`, `CHECKOUT_PARAM_ACTION = 'acao'`, `CHECKOUT_PARAM_STEP = 'passo'`,
`CHECKOUT_PARAM_ORIGIN = 'origem'`, mais um helper `checkoutUrl(options)` que monta a URL. Os
pontos de entrada usam só o helper.

**O que nunca vai para a URL**: dados do cartão, CPF/CNPJ e a confirmação de perda de recursos. Ao
recarregar em `passo=forma` sem a confirmação em memória, o wizard volta para `passo=plano` se o
preview tiver perdas (ver §5.1).

### 2.2 Destinos de `origem`

| `origem` | `backTo` do `PageHeader` | Botão final ("Concluir") |
|----------|--------------------------|--------------------------|
| `plano` (padrão) | `{ to: '/admin/plan', label: 'Plano' }` | "Voltar para o plano" → `/admin/plan` |
| `ia` | `{ to: '/admin/ai-models', label: 'Modelos de IA' }` | "Voltar para Modelos de IA" → `/admin/ai-models` |
| `compras` | `{ to: '/admin/purchases', label: 'Compras' }` | "Voltar para Compras" → `/admin/purchases` |
| `agente-novo` | `{ to: '/admin/plan', label: 'Plano' }` | "Ir para o painel do agente" → `/admin` |

### 2.3 `/admin/plan/cartao`

Página "Trocar cartão" (§7). Parâmetro: `agente` (obrigatório). Volta sempre para `/admin/plan`.

### 2.4 Guarda de agente e de dono

1. Sem `agente` ou com `agente` que não existe na lista do usuário: `ErrorState` com
   "Pagamento não encontrado." e o botão "Voltar para o plano".
2. `agente` diferente do agente selecionado, **sem** `compra`: o wizard não troca o agente sozinho.
   Mostra um `Alert tone="info"`: "Este pagamento é do agente **{nome}**." com a ação
   `Button size="sm" variant="primary"` "Trocar para {nome}" (chama `selectAgent`). O passo só aparece
   depois da troca.
3. Com `compra`, o agente da URL pode ser diferente do selecionado (vem de `/admin/purchases`). Nesse caso o
   selo "Agente ativo" do `PageHeader` mostra o nome do agente da compra.
4. O agente selecionado muda pelo seletor do menu enquanto o wizard está aberto (sem `compra`):
   `navigate('/admin/plan', { replace: true })`.
5. Quem não é dono (`plan.canChange === false`), sem `compra`: `Alert tone="info" icon="lock"` "Só o
   dono do agente pode pagar, trocar o cartão ou cancelar." e o botão "Voltar para o plano". Com
   `compra`, o membro acompanha o passo 4 sem "Cancelar pagamento" nem "Gerar novo" (como o
   `isOwner` do diálogo atual).
6. `plano=free`, `plano` fora do catálogo ou `tokens` fora de `catalog.tokenPacks`: `ErrorState`
   "Este plano não está disponível para assinatura." / "Este pacote não está disponível." com
   "Voltar para o plano" / "Voltar para Modelos de IA".

---

## 3. Fluxos

### 3.1 Assinatura (upgrade, plano pago sem assinatura, mensal → anual, agente novo)

```
/admin/plan ── "Assinar e pagar" ──► checkout?tipo=assinatura&plano=business&ciclo=monthly&agente=12
  1 Plano e ciclo   preview → "O que muda" (+ checkbox se houver perdas) → Continuar
  2 Pagador         só se a conta não tiver CPF/CNPJ → Continuar (grava no perfil)
  3 Forma           PIX | Boleto | Cartão (formulário inline) → "Gerar PIX de R$ 249,00" / "Pagar R$ 249,00"
                    └─ cobrança criada → URL vira ?compra=987 (replace)
  4 Pagamento       PIX/boleto aguardando (atualiza sozinho) | cartão processando
                    └─ pago → Concluído
```

### 3.2 Tokens avulsos

```
/admin/ai-models ── "Comprar" (5M) ──► checkout?tipo=tokens&tokens=5000000&agente=12&origem=ia
  1 Pacote          pacote marcado; dá para trocar por outro → Continuar
  2 Pagador / 3 Forma / 4 Pagamento: iguais à assinatura
```

### 3.3 Retomar (`compra`)

`/admin/plan` "Ver pagamento" / "Pagar agora", histórico "Ver PIX" / "Ver boleto" / "Cancelar" →
`checkout?compra=987&agente=12&origem=…` (+ `tipo`, `plano`, `ciclo` ou `tokens` quando conhecidos,
para "Começar de novo"). Entra direto no passo 4, com os passos 1 a 3 concluídos e travados.

### 3.4 Plano sem pagamento (na própria `PlanPage`, sem navegar)

"Agendar troca", "Escolher" (troca imediata, ex.: Gratuito sem assinatura) e "Cancelar assinatura"
(Gratuito com assinatura): `InlineConfirm` dentro do cartão "Trocar plano" (§6.2).

---

## 4. Layout do wizard (`CheckoutPage`)

### 4.1 Estrutura

```
<div class="flex flex-col gap-5">
  PageHeader  backTo={origem} agentName={agente} title={título do pedido}
              description="Pagamento no próprio painel. Nenhuma página externa é aberta."
  <div aria-live="polite" class="sr-only">{anúncio do passo}</div>
  CheckoutStepper
  <div class="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,1fr)_340px]">
    OrderSummary  (variant="compact", só < lg, ANTES do passo)    class="lg:hidden"
    Card as="section" | as="form"   ← o passo atual (§5)
      CardHeader (título do passo, h2 com tabIndex=-1)
      …conteúdo…
      CardFooter (Voltar | Continuar)
    OrderSummary  (variant="full", só ≥ lg)                       class="max-lg:hidden lg:sticky lg:top-6"
  </div>
</div>
```

- O `Card` do passo usa `as="form"` nos passos com envio (pagador e cartão), com `noValidate` e
  `onSubmit`. Os demais usam `as="section"` com `aria-labelledby` = id do h2.
- Largura: o conteúdo do passo vai até `max-w-[760px]` dentro da coluna (`[&>*]:max-w-[760px]` não é
  preciso; os formulários já são estreitos). A grade só passa a duas colunas em `lg` (1024 px).
- Fundo da página: o branco do `AdminLayout` (o mesmo das outras páginas); a separação vem da borda dos cartões.

### 4.2 Título da página (`PageHeader.title`)

| Situação | Título |
|----------|--------|
| Assinatura nova ou upgrade | "Assinar {plano} ({mensal\|anual})", ex.: "Assinar Business (mensal)" |
| Mensal → anual do mesmo plano | "Mudar {plano} para anual" |
| Tokens | "Comprar {5.000.000} tokens" (`formatInteger`) |
| `compra` de assinatura | "Pagamento do plano {plano}" |
| `compra` de renovação | "Renovação do plano {plano}" |
| `compra` de tokens | "Pagamento de {5.000.000} tokens" |

(Os três últimos são os títulos de `dialogTitleOf` em `PurchaseHistoryTable.tsx`; mova a função para um
arquivo compartilhado.)

### 4.3 Carregamento inicial

Enquanto carrega o catálogo (`usePlanStore`), o plano (`useAgentPlan`) e o perfil de cobrança
(`PaymentService.getBillingProfile`): stepper em esqueleto (4 círculos `Skeleton`), e no lugar do passo
`LoadingState rows={3} rowClassName="h-16" label="Preparando o pagamento…"`. O resumo lateral mostra
`Skeleton` nas linhas de valor. Com `compra`, o rótulo é "Consultando o pagamento…".

### 4.4 Rodapé do passo

`CardFooter` do kit (no celular, empilha invertido e os botões ocupam a largura toda):

- À esquerda, como `note` ou primeiro filho com `mr-auto max-md:mr-0`: "Voltar" (`variant="ghost"`
  `icon="back"`). Não aparece no passo 1 nem no passo 4.
- À direita: a ação primária do passo (`variant="primary"`, `size="lg"`).
- No passo 1, à esquerda: "Cancelar" (`variant="ghost"`) → destino de `origem`, sem confirmação (nada foi
  criado ainda).
- Durante um envio, todos os botões do rodapé e os itens do stepper ficam `disabled` e o primário com
  `loading`.

---

## 5. Passos

Cabeçalho de cada passo: `CardHeader` com `icon` e `titleId="checkout-passo-titulo"`. O `h2` recebe
`tabIndex={-1}` e o foco a cada troca de passo (§9). Em todos os passos, o texto de ajuda é
`text-[13px] text-ink-2` e a nota secundária `text-[12.5px] text-ink-3`.

### 5.1 Passo 1 (assinatura): "Plano e ciclo"

- **CardHeader**: `icon="card"`, título "Plano e ciclo", subtítulo "Confira o que muda no agente antes de
  pagar.". `actions`: `CycleToggle` (o mesmo da `PlanPage`), **só** quando o plano de destino é diferente
  do atual. Trocar o ciclo atualiza `ciclo` na URL (`replace`), refaz o preview e desmarca o checkbox.
  Na troca mensal → anual do mesmo plano o ciclo é fixo, e no lugar do toggle aparece o selo
  `StatusBadge tone="info"` "Anual".
- **Plano escolhido** (`SelectedPlanRow`, novo, simples): linha `rounded-xl border border-ava-500
  bg-ava-50 shadow-[inset_0_0_0_1px_var(--color-ava-500)] p-3.5`, com o nome (`font-brand text-base
  font-semibold`), o preço (`formatPlanPrice`: `main` em `font-brand text-[22px]`, `unit`, `note` e
  `savings` como no `PlanCard`) e os tokens do mês (`formatPlanTokens`). À direita, o link
  `ButtonLink variant="ghost" size="sm"` "Escolher outro plano" → `/admin/plan#plano-trocar-titulo`.
- **O que muda**: subtítulo `h3` "O que muda" (`text-sm font-semibold text-ink`) e, abaixo, o
  `PlanChangeSummary` atual, sem alterações, com:
  - `intro`: "A troca vale quando o pagamento for confirmado. Até lá, o plano atual continua.";
  - `lost`, `gained`, `toFree=false`, `fromTokens`, `newMonthlyTokens`, `monthlyRemainingAfter` e
    `referencePrice` do `preview(planKey, ciclo)`, como hoje.
- **Confirmação** (só se `lost.length > 0`): `Checkbox` do kit, logo abaixo do resumo, com o rótulo
  "Entendi que os recursos marcados em vermelho serão desligados quando o pagamento for confirmado.".
  O `aria-describedby` aponta para o bloco "Serão desligados".
- **Estados**:
  - preview carregando: `LoadingState rows={2} rowClassName="h-20" label="Consultando a troca…"`;
  - erro no preview: `ErrorState` "Não foi possível consultar a troca de plano." com `onRetry`;
  - agente novo (`origem=agente-novo`): `Alert tone="ok" icon="check"` acima do plano: "Agente criado no
    plano Gratuito. Assine o plano escolhido para liberar os recursos.";
  - pagamento desligado no catálogo: `Alert tone="warn"` "Pagamento indisponível no momento." e
    "Continuar" desabilitado;
  - o 409 `plan_change_confirmation_required` do passo 3 devolve para cá com `Alert tone="err" live`:
    "Esta troca desliga recursos do agente. Confirme abaixo para continuar." e o checkbox desmarcado.
- **Rodapé**: "Cancelar" (ghost, esquerda) · "Continuar" (primário, `icon` nenhum). "Continuar" fica
  desabilitado enquanto o preview carrega, se o preview falhou, se o pagamento está desligado ou se há
  perdas e o checkbox não está marcado. Ao continuar: `passo=pagador` (sem CPF/CNPJ) ou `passo=forma`.
- **Ao enviar a assinatura** (passo 3), `confirm` vai `true` se não houve perdas ou se o checkbox foi
  marcado. É o mesmo contrato de hoje (`SubscriptionPaymentMode.confirm`).

### 5.1-T Passo 1 (tokens): "Pacote de tokens"

- **CardHeader**: `icon="spark"`, "Pacote de tokens", subtítulo "Somam ao saldo e são usados depois dos
  tokens do plano. Não vencem.".
- **Escolha**: `RadioCardGroup` (`name="checkout-pacote"`, legenda "Pacote", `hideLegend`) com um
  cartão por `catalog.tokenPacks`; a grade passa para `md:grid-cols-3` (prop `className` ou variação
  `columns={3}` no kit). Cada opção:
  - `title`: `formatTokenAmount(tokens)` + " tokens";
  - `description`: preço em R$ (`font-ui-mono font-semibold text-ink`) e, abaixo, "US$ 4,50 × cotação
    R$ 5,50" (`text-[12px] text-ink-3`).
  - Pacote indisponível: o `<input>` com `disabled`, o cartão com `bg-gray-50 opacity-70
    cursor-not-allowed` e o motivo (`unavailableReason`) visível na `description`. Isso pede uma prop
    `disabled?: boolean` por opção no `RadioCardGroup` (mudança pequena no kit).
- Trocar o pacote atualiza `tokens` na URL (`replace`).
- **Rodapé**: "Cancelar" · "Continuar" (desabilitado se o pacote marcado estiver indisponível ou se o
  pagamento estiver desligado).

### 5.2 Passo 2: "Dados do pagador"

Só aparece se `getBillingProfile().dados.hasCpfCnpj` for falso. Caso contrário, o stepper mostra o passo
concluído com a legenda "Já informado" e "Voltar" do passo 3 vai direto ao passo 1.

- **Card** `as="form"` (`noValidate`, `onSubmit` → `handlePayer` atual), `CardHeader icon="user"`
  "Dados do pagador".
- Texto: "Para emitir a cobrança, informe o CPF ou CNPJ de quem paga. Ele fica guardado na sua conta para
  os próximos pagamentos."
- `CpfCnpjField id="checkout-cpf-cnpj"`, `max-w-[320px]`, com foco ao entrar no passo (o foco vai para
  o h2 e depois o usuário tabula; **não** use `autoFocus` aqui, ver §9).
- Erros (iguais aos de hoje): "Informe um CPF ou CNPJ válido." e a mensagem da API ou "Não foi possível
  guardar o CPF ou CNPJ.".
- **Rodapé**: "Voltar" · "Continuar" (`type="submit"`, `loading={savingPayer}`).

### 5.3 Passo 3: "Forma de pagamento"

- **CardHeader**: `icon="card"`, "Forma de pagamento", subtítulo "Escolha como pagar. Tudo acontece aqui no
  painel.".
- **Seletor** (`PaymentMethodPicker`, novo, §6.4): três cartões de rádio na ordem de `PAYMENT_METHODS`:

  | Forma | Ícone | Título | Descrição |
  |-------|-------|--------|-----------|
  | `pix` | `qr` | PIX | "Confirmação em poucos segundos." |
  | `boleto` | `file` | Boleto | "Compensação em até 3 dias úteis." |
  | `credit_card` | `card` | Cartão de crédito | Tokens: "Aprovação na hora." · Assinatura: "Aprovação na hora. As próximas cobranças usam este cartão." |

  Forma fora de `catalog.payments.methods`: cartão desabilitado e a descrição trocada por "{Forma}
  indisponível no momento." (visível, não só na dica). A primeira forma disponível vem marcada.
- **Conteúdo da forma marcada**, abaixo do seletor, num bloco `mt-4 border-t border-gray-100 pt-4`
  com `role="group"` e `aria-labelledby` do título da forma:
  - **PIX**: "O QR Code e o código "copia e cola" aparecem em seguida. A confirmação costuma levar poucos
    segundos."
  - **Boleto**: "A linha digitável e o PDF aparecem em seguida. A compensação leva até 3 dias úteis."
  - **Cartão**: o `CreditCardForm` inline, sem o botão próprio (ver abaixo), com
    `idPrefix="checkout-cartao"` e `defaultHolder` como hoje. Logo acima dos campos, a nota com
    `icon="shield"` (`text-[12.5px] text-ink-2`, ícone `text-ok`): "Os dados do cartão são enviados com
    segurança para o processamento e não ficam guardados no AvaBot."
- **Erros** (`Alert live`, entre o seletor e o conteúdo da forma):

  | Caso | Tom | Texto | Ação |
  |------|-----|-------|------|
  | Cartão recusado (status `refused` ou 402) | `err` | "Pagamento recusado pelo emissor do cartão. Confira os dados ou use outra forma de pagamento." | nenhuma; número e CVV limpos, foco no número |
  | 503 | `err` | "Pagamento indisponível no momento." | "Tentar de novo" (`size="sm"`) |
  | Outro erro | `err` | `result.mensagem` ou "Não foi possível iniciar o pagamento." | nenhuma |
  | Pagamento desligado | `warn` | "Pagamento indisponível no momento." | primário desabilitado |
  | Pacote indisponível (tokens) | `warn` | `unavailableReason` ou "Pacote indisponível para pagamento." | primário desabilitado |

- **409**:
  - tokens com compra pendente (`dados` é checkout): vai para o passo 4 da compra devolvida e mostra
    nele o `Alert tone="info" live` "Já existe um pagamento pendente deste pacote. Ele foi reaberto.";
  - `subscription_pending`: idem, com "Já existe uma assinatura aguardando pagamento. Ela foi reaberta.";
  - `plan_change_confirmation_required` (ou `lostFeatures`): volta para o passo 1 (§5.1, estados).
- **Rodapé**: "Voltar" · primário conforme a forma:
  - PIX: "Gerar PIX de R$ 249,00" (`icon="qr"`);
  - Boleto: "Gerar boleto de R$ 249,00" (`icon="file"`);
  - Cartão: "Pagar R$ 249,00" (`icon="lock"`), `type="submit"` com `form="checkout-cartao-form"`.
- **Mudança no `CreditCardForm`** (para o dev, sem alterar o comportamento): props opcionais
  `formId?: string` (id do `<form>`) e `hideSubmit?: boolean` (não renderiza o botão interno); o envio
  continua por `onSubmit(card, holder) → CardSubmitOutcome`, e a limpeza de número/CVV/tudo continua
  dentro do formulário. O wizard só passa o `loading` para o botão do rodapé (`cardBusy`).
- Trocar a forma limpa o erro. Durante o envio, o seletor fica desabilitado (`fieldset disabled`).
- **Privacidade (sem mudança)**: nada do cartão em estado do wizard, store, URL, storage ou console. Sair
  do passo 3 (Voltar, stepper, navegar para fora) desmonta o formulário e apaga os campos.

### 5.4 Passo 4: "Pagamento"

Usa `usePaymentStatus(purchaseId, initialCheckout)`, como o diálogo (polling a cada 3 s, até 30 min).

- **CardHeader** muda conforme o estado, sempre com `titleId="checkout-passo-titulo"`. À direita
  (`actions`), o `StatusBadge` da compra, com os mesmos tons do histórico (`PAYMENT_BADGES`); no estado
  pendente, `StatusBadge pulse` (o ponto piscando do kit).

| Estado | Ícone | Título | Subtítulo |
|--------|-------|--------|-----------|
| `pending` + PIX | `qr` | "Pague com PIX" | "Abra o app do banco e leia o QR Code, ou copie o código." |
| `pending` + boleto | `file` | "Pague o boleto" | "Pague pela linha digitável ou pelo PDF." |
| `pending` + cartão | `card` | "Processando o pagamento" | "Pagamento em processamento. Esta tela atualiza sozinha." |
| `paid` | `check` (`iconTone="ok"`) | "Pagamento confirmado" | (ver Concluído) |
| `expired` | `clock` (`iconTone="warn"`) | "PIX expirado" / "Boleto vencido" | — |
| `canceled` | `x` | "Pagamento cancelado" | — |
| `refused` | `x` (`iconTone="danger"`) | "Pagamento recusado" | — |
| `refunded` | `back` (`iconTone="danger"`) | "Pagamento estornado" | — |
| `review` | `eye` (`iconTone="warn"`) | "Pagamento em revisão" | — |
| carregando | — | "Pagamento" | `LoadingState rows={0} label="Consultando o pagamento…"` |

- **Pendente, PIX**: `PixPanel` atual, sem mudanças, centrado no cartão. No desktop, layout em duas
  colunas dentro do cartão (`md:grid md:grid-cols-[208px_minmax(0,1fr)] md:items-center md:gap-6
  md:text-left`): QR à esquerda; valor, validade, "Copiar código PIX" e o texto de atualização à direita.
  Isso pede uma prop `layout?: 'stack' | 'split'` no `PixPanel` (padrão `stack`).
  - Abaixo, a lista "Como pagar" (`ol`, `text-[13px] text-ink-2`, números em círculos `bg-ava-50
    text-ava-700`): "Abra o app do seu banco e escolha pagar com PIX." / "Leia o QR Code ou cole o código
    copiado." / "Confirme o valor. Esta tela muda sozinha quando o pagamento for confirmado.".
- **Pendente, boleto**: `BoletoPanel` atual, sem mudanças.
- **Retomada** (`compra`) e conflito 409: o `Alert tone="info"` correspondente fica acima do painel.
- **Atualização automática**: abaixo do painel, uma linha `text-[12px] text-ink-3` com o ponto
  `animate-blink`: "Atualizando automaticamente…". Quando `status.timedOut`: `Alert tone="warn"` "A
  atualização automática parou. Se já pagou, atualize para ver a confirmação." com "Atualizar"
  (`icon="refresh"`, `size="sm"`). Com `status.error` sem timeout: "Não foi possível atualizar agora.
  Tentando de novo…".
- **Rodapé enquanto pendente**:
  - esquerda: "Cancelar pagamento" (`variant="dangerGhost"`), só dono e só PIX/boleto. Abre o
    `InlineConfirm` (§6.3) **no lugar do rodapé**:
    - título: "Cancelar este pagamento?";
    - texto PIX: "O PIX deixa de valer e a compra fica como cancelada. Se já pagou, aguarde a
      confirmação.";
    - texto boleto: "O boleto deixa de valer e a compra fica como cancelada. Se já pagou, não cancele: a
      compensação leva até 3 dias úteis.";
    - botões: "Voltar" (secundário) · "Cancelar pagamento" (`danger`, `loading={canceling}`);
    - sucesso: toast "Pagamento cancelado." e o passo vai ao estado `canceled`.
  - direita: "Pagar depois" (secundário) → destino de `origem`. Abaixo do rodapé não há texto; a compra
    continua no histórico como "Aguardando pagamento".
- **Expirado**: `Alert tone="warn" live` "Este PIX expirou. Gere um novo." / "Este boleto venceu. Gere um
  novo.". Rodapé: dono e fluxo novo: "Gerar novo PIX"/"Gerar novo boleto" (primário, `icon="refresh"`,
  refaz `startCharge` e substitui `compra` na URL); dono em retomada com `tipo` conhecido: "Começar de
  novo" (primário) → mesmo checkout sem `compra`, no passo 3; senão só o botão de volta da `origem`.
- **Cancelado**: `Alert tone="info" live` "Pagamento cancelado. Nada foi cobrado.". Rodapé: "Pagar de
  novo" (primário; fluxo novo: destrava e vai ao passo 3; retomada: "Começar de novo") e o botão de volta.
- **Recusado** (cartão, assíncrono): volta ao passo 3 com o erro de recusa (§5.3). Em retomada:
  `Alert tone="err"` com o texto de recusa e "Começar de novo".
- **Estornado / Em revisão**: `Alert tone="warn" live` com os textos de hoje. Rodapé: só o botão de volta.

### 5.5 Concluído (`paid`)

O passo 4 vira a tela de sucesso, e os quatro itens do stepper ficam concluídos.

- Bloco central `flex flex-col items-center gap-2.5 py-4 text-center`, `role="status"`:
  - círculo `h-14 w-14 rounded-full bg-ok-bg text-ok` com `check` `h-7 w-7`;
  - "Pagamento confirmado" (já é o h2 do `CardHeader`; aqui não repete o título);
  - o que foi liberado (`text-[13.5px] text-ink-2`): "O agente agora está no plano {Business}." ou
    "5.000.000 tokens adicionados ao saldo avulso.";
  - `text-[12.5px] text-ink-3`: "R$ 249,00 · Visa final 4242" ou "R$ 249,00 · PIX".
- `KeyValueList` abaixo (`mt-2`), só na assinatura: "Plano" (Business, mensal), "Próxima cobrança"
  (data, se a API devolver; senão a linha não aparece), "Forma de pagamento".
- **Rodapé**: "Ver histórico de compras" (secundário → `/admin/plan#plano-historico` ou
  `/admin/purchases` se `origem=compras`) · botão final da `origem` (primário, ver §2.2).
- `onPaid` faz o mesmo que `handlePaid` da `PlanPage` hoje: recarrega o plano, a assinatura, o histórico e
  `loadAgents()` (travas do menu). Nos tokens, recarrega a cota (como o `TokenPacksCard`).

---

## 6. Componentes novos

Todos em `frontend/src/components/admin/payments/checkout/` (ou `ui/` para os genéricos marcados).

### 6.1 `CheckoutStepper` (genérico: `ui/Stepper`)

```ts
interface StepperStep { id: string; label: string; hint?: string }   // hint: "Já informado"
interface StepperProps {
  steps: StepperStep[]
  current: string                 // id do passo atual
  completed: string[]             // ids concluídos
  /** ids concluídos que aceitam clique (antes da cobrança ser criada). */
  navigable: string[]
  onSelect: (id: string) => void
  disabled?: boolean              // durante um envio
  label?: string                  // padrão "Etapas do pagamento"
}
```

- **Marcação**: `<nav aria-label="Etapas do pagamento"><ol class="m-0 flex list-none p-0">`. Cada `li`:
  - concluído e navegável: `<button type="button">` com o rótulo acessível "{label}, concluído. Voltar
    para este passo.";
  - concluído e travado: `<span>` com `sr-only` ", concluído";
  - atual: `<span aria-current="step">`;
  - futuro: `<span>` com `sr-only` ", não iniciado".
- **Visual (≥ md)**: itens em linha, `flex-1`, ligados por um filete `h-0.5 flex-1 rounded-full`
  (`bg-ava-600` entre concluídos, `bg-gray-200` nos demais). Indicador `h-8 w-8 rounded-full grid
  place-items-center text-[13px] font-semibold`:
  - concluído: `bg-ava-600 text-white` com `check` `h-4 w-4`;
  - atual: `bg-white text-ava-700 border-2 border-ava-600 shadow-[0_0_0_4px_var(--color-ava-100)]`;
  - futuro: `bg-white text-ink-3 border border-gray-300`.
  Rótulo abaixo do indicador (`text-[12.5px] font-medium`, atual `text-ink`, concluído `text-ink-2`, futuro
  `text-ink-3`), `hint` em `text-[11.5px] text-ink-3`. O conjunto fica num `Card` com `p-4 md:px-6`.
- **Visual (< md)**: só a linha "Passo 2 de 4" (`text-[12px] font-medium text-ink-3`) + o rótulo do
  atual (`font-brand text-[15px] font-semibold text-ink`) e uma barra de 4 segmentos
  (`grid grid-cols-4 gap-1.5`, cada um `h-1.5 rounded-full`, `bg-ava-600` concluído/atual,
  `bg-gray-200` futuro). A `ol` continua no DOM com os itens em `sr-only`, para leitores de tela; os
  concluídos navegáveis aparecem como o link "Voltar para {label anterior}" quando houver.
- **Hover/foco** dos botões: `hover:bg-ava-50 rounded-xl`, `focus-visible:outline-2
  focus-visible:outline-offset-2 focus-visible:outline-ava-600`, alvo mínimo `min-h-11`.
- `disabled`: botões com `disabled` e `opacity-60`.

### 6.2 `OrderSummary`

```ts
interface OrderSummaryProps {
  variant: 'full' | 'compact'
  kind: 'subscription' | 'tokens'
  lines: { label: string; value: ReactNode; numeric?: boolean }[]
  total: { amount: number | null; unit?: 'por mês' | 'por ano' | null; note?: string | null }
  method?: PaymentMethod | null           // aparece depois do passo 3
  card?: CardSummaryInfo | null
  loading?: boolean
}
```

- **full** (desktop): `Card as="aside" aria-labelledby="checkout-resumo-titulo"`, `p-5`:
  - `h2` "Resumo do pedido" (`font-brand text-[15px] font-semibold`);
  - `dl` com as linhas (`grid grid-cols-[auto_1fr] gap-x-3 gap-y-2 text-[13px]`, `dt text-ink-3`,
    `dd text-right font-medium text-ink`, numérico com `font-ui-mono tabular-nums`):
    - assinatura: "Plano" (Business), "Ciclo" (Mensal/Anual), "Tokens do mês" (5 milhões), "Vale a
      partir de" ("Confirmação do pagamento");
    - tokens: "Pacote" (5.000.000 tokens), "Preço em dólar" (US$ 4,50), "Cotação" (R$ 5,50);
    - depois do passo 3: "Forma" (PIX / Boleto / "Visa •••• 4242").
  - filete `border-t border-gray-100` e o total: rótulo "Total" (`text-[13px] text-ink-2`), valor
    `font-brand text-[26px] font-semibold tracking-[-0.02em] tabular-nums text-ink` + unidade
    `text-[12.5px] text-ink-3` ("por mês"/"por ano"), e `note` (`text-[12px] text-ink-3`, ex.:
    "Equivale a R$ 207,50 por mês" ou "US$ 4,50 × cotação R$ 5,50").
  - rodapé do resumo, `rounded-xl bg-gray-50 px-3.5 py-3 text-[12px] text-ink-2`, com `shield` `text-ok`:
    "Pagamentos processados pelo Asaas. Os dados do cartão são enviados com segurança e não ficam
    guardados no AvaBot."
- **compact** (celular): `<details class="group rounded-2xl border border-gray-200 bg-white
  shadow-card">` com `<summary>` `min-h-12 px-4 flex items-center justify-between` contendo "Resumo"
  (`text-[13px] font-medium text-ink-2`), o item (Business · mensal) truncado e o total
  (`font-ui-mono font-semibold text-ink`), mais um `chevron` que gira (`group-open:rotate-180`,
  `motion-reduce:transition-none`). O conteúdo aberto é o mesmo do `full` sem o título.
- O total nunca some: com preço ainda carregando, `Skeleton h-7 w-28`.

### 6.3 `InlineConfirm` (genérico: `ui/InlineConfirm`)

Substitui o `ConfirmDialog` em: troca de plano sem pagamento, cancelar assinatura (dois lugares) e
cancelar pagamento.

```ts
interface InlineConfirmProps {
  id: string                       // para aria-controls do botão que abriu
  title: string
  children: ReactNode              // mensagem ou PlanChangeSummary
  confirmLabel: string
  cancelLabel?: string             // padrão "Voltar"
  tone?: 'primary' | 'danger'      // botão e borda
  icon?: AdminIconName
  loading?: boolean
  onConfirm: () => void
  onCancel: () => void             // devolve o foco ao botão que abriu
}
```

- Marcação: `<div role="region" id aria-labelledby={titleId} class="rounded-2xl border p-4 md:p-5">`.
  Tom `primary`: `border-ava-200 bg-ava-50/60`; tom `danger`: `border-err-line bg-err-bg/50`.
- Cabeçalho: ícone `h-[34px] w-[34px] rounded-[10px]` (tons de `CardHeader`) + `h3` `font-brand
  text-[15px] font-semibold text-ink` com `tabIndex={-1}`, que recebe o foco ao abrir.
- Corpo: `mt-3 text-[13px] text-ink-2`.
- Ações: `mt-4 flex flex-wrap justify-end gap-2.5`, no celular `max-md:flex-col-reverse
  max-md:[&>button]:w-full`. Cancelar (secundário) · Confirmar (`primary` ou `danger`, `loading`).
- Teclado: `Escape` dentro da região chama `onCancel`. Sem trava de foco (não é modal).
- Abertura: sem animação de escala; `animate-modal-fade` (0,15 s) com `motion-reduce:animate-none`.
  Depois de abrir, `scrollIntoView({ block: 'nearest', behavior: reduceMotion ? 'auto' : 'smooth' })`.
- O botão que abriu fica com `aria-expanded="true"` e `aria-controls={id}`.

### 6.4 `PaymentMethodPicker`

`fieldset` com `legend` sr-only "Forma de pagamento", um wrapper `@container` e `grid grid-cols-1 gap-2.5 @2xl:grid-cols-3` (três colunas só quando o cartão do passo passa de 672 px; na coluna do desktop com o resumo ao lado, as opções ficam empilhadas). Cada
opção é um `label` como o do `RadioCardGroup` (`has-checked:border-ava-500 has-checked:bg-ava-50
has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]`), com:

- `input type="radio" name="checkout-forma"` visível no canto (`accent-ava-600`), `aria-describedby`
  para a descrição;
- ícone `h-9 w-9 rounded-[10px] bg-ava-50 text-ava-700` (marcado: `bg-white`);
- título `text-[13.5px] font-semibold text-ink` e descrição `text-[12.5px] text-ink-2`;
- desabilitado: `input disabled`, cartão `bg-gray-50 border-gray-200 cursor-not-allowed`, título
  `text-ink-3`, descrição "{Forma} indisponível no momento.".

As setas do teclado trocam a forma (rádio nativo).

### 6.5 `CheckoutLayout`

Componente de layout reaproveitado pelo checkout e pela página "Trocar cartão": recebe `stepper?`,
`summary` (`{ full, compact }`) e `children` (o cartão do passo), e monta a grade de §4.1.

---

## 7. Página "Trocar cartão" (`/admin/plan/cartao`)

- `PageHeader` com `backTo={{ to: '/admin/plan', label: 'Plano' }}`, `agentName`, título "Trocar cartão" e
  descrição "O cartão novo vale para as próximas cobranças da assinatura.".
- `CheckoutLayout` sem stepper. Cartão principal `as="form"` (`id="assinatura-cartao-form"`):
  `CardHeader icon="card"` "Cartão novo", a nota de segurança (§5.3) e o `CreditCardForm`
  (`idPrefix="assinatura-cartao"`, `hideSubmit`, `formId`).
- Rodapé: "Cancelar" (ghost → `/admin/plan`) · "Salvar cartão" (primário, `icon="lock"`, `type="submit"`,
  `form=…`, `loading`).
- Erros (`Alert live` acima do formulário): "Pagamento recusado pelo emissor do cartão. Confira os dados ou
  use outro cartão." (402, limpa número e CVV) · "Pagamento indisponível no momento." (503) · a
  mensagem da API ou "Não foi possível trocar o cartão.".
- Sucesso: toast "Cartão atualizado: Visa final 4242." e `navigate('/admin/plan')`.
- Resumo lateral: título "Assinatura", linhas "Plano" (Business, mensal), "Cartão atual" (`formatCardSummary`),
  "Próxima cobrança" (data), "Valor" (R$), e a mesma nota de privacidade.
- Guarda: sem assinatura ativa/atrasada no cartão, ou quem não é dono → `Alert tone="info"` "Não há
  assinatura no cartão para trocar." e "Voltar para o plano".

---

## 8. Página de plano e pontos de entrada

### 8.1 `PlanPage`

| Ponto | Hoje | Agora |
|-------|------|-------|
| Cartão de plano, ação `subscribe` ("Assinar e pagar", "Mudar para anual e pagar") | preview + `ConfirmDialog` + `PaymentDialog` | `navigate(checkoutUrl({ tipo: 'assinatura', agente, plano, ciclo: viewCycle, origem: 'plano' }))`. Sem preview na `PlanPage` (o preview passa para o passo 1). |
| Ação `schedule` ("Agendar troca", "Mudar para mensal") | preview + `ConfirmDialog` | preview (botão com `loading`) e então `InlineConfirm` (tom `primary`, `icon="clock"`) abaixo do `PlanPicker`, dentro do cartão "Trocar plano". Título "Agendar a troca para o plano {Pro}?", corpo `PlanChangeSummary` (intro "A troca vale a partir de {08/01/2027}, na renovação. Até lá, o plano atual continua e não há cobrança extra."), botões "Voltar" · "Agendar troca". Com perdas, o tom passa a `danger`. |
| Ação `change` ("Escolher", troca imediata) | idem | igual ao `schedule`, título "Trocar para o plano {X}?", intro "A troca vale na hora.", confirmar "Trocar para {X}". |
| Ação `cancel` (Gratuito com assinatura) | `ConfirmDialog` | `InlineConfirm` tom `danger`, no mesmo lugar, com o texto do cancelamento (§8.2). |
| 402 `payment_required` vindo de `change` | abre `PaymentDialog` | `navigate(checkoutUrl({ tipo: 'assinatura', … }))`. |
| `?agente=&assinar=&ciclo=` (agente novo) | abre `PaymentDialog` | `<Navigate replace>` para `checkoutUrl({ …, origem: 'agente-novo' })`. A `AgentFormPage` passa a navegar direto para o checkout. |

- Só um `InlineConfirm` aberto por vez. Abrir outro plano fecha o anterior. O `PlanCard` do plano em
  revisão fica com `ring-2 ring-ava-300 ring-offset-2` (ou `ring-err-line` com perdas), e o botão dele com
  `aria-expanded`.
- Enquanto o `InlineConfirm` envia, todos os botões do `PlanPicker` ficam `locked` (como hoje com
  `busyKey`).
- Sucesso: os mesmos toasts de hoje; o painel fecha e o foco vai para `#plano-atual-titulo` (troca
  imediata) ou para o cartão "Assinatura" (agendamento).

### 8.2 `SubscriptionCard`

- "Ver pagamento" e "Pagar agora" (alerta de atraso) viram `ButtonLink` para
  `checkoutUrl({ compra: pendingPurchaseId, agente, tipo: 'assinatura', plano, ciclo, origem: 'plano' })`.
- "Assinar" (agente antigo em plano pago sem assinatura): `ButtonLink` para
  `checkoutUrl({ tipo: 'assinatura', agente, plano: plan.planKey, ciclo: plan.billingCycle })`.
- "Trocar cartão": `ButtonLink` para `/admin/plan/cartao?agente={id}`. O `Modal` sai do componente.
- "Cancelar assinatura": abre o `InlineConfirm` (tom `danger`, `icon="alert"`) **no lugar do `CardFooter`**
  (o rodapé cinza some enquanto a região está aberta):
  - título "Cancelar a assinatura?";
  - texto: "O plano {Business} continua valendo até {08/01/2027}, o fim do período já pago. Depois disso,
    o agente passa para o Gratuito e as configurações ficam guardadas. Nenhuma nova cobrança será feita.";
  - botões "Manter assinatura" · "Cancelar assinatura" (`danger`, `loading={canceling}`);
  - sucesso: toast "Assinatura cancelada. O plano vale até {data}." e o cartão mostra o estado
    "Cancelada — vale até …".
- `onOpenPayment` e `onSubscribe` saem das props; o cartão recebe `agentId` para montar os links.

### 8.3 `TokenPacksCard` (`/admin/ai-models`)

"Comprar" vira `ButtonLink` (`size="sm"`, `variant="primary"`, `icon="card"`, `w-full`) para
`checkoutUrl({ tipo: 'tokens', agente, tokens, origem: 'ia' })`. Desabilitado: continua `Button disabled`
com a dica no `span`, como hoje (um link não fica desabilitado). O `PaymentDialog` sai do componente.

### 8.4 `PurchaseHistoryTable` (plano e `/admin/purchases`)

- "Ver PIX"/"Ver boleto": `ButtonLink size="sm"` para `checkoutUrl({ compra: row.agentPurchaseId, agente:
  row.agentId, origem: showAgent ? 'compras' : 'plano', …tipo/plano/ciclo/tokens da linha })`.
- "Cancelar": `ButtonLink size="sm" variant="dangerGhost"` para a mesma URL com `acao=cancelar`. O
  `useConfirm` sai do componente.
- O `PurchaseHistoryCard` da `PlanPage` ganha `id="plano-historico"` (âncora do "Ver histórico de
  compras").

### 8.5 O que sai

- `PaymentDialog.tsx` deixa de existir como modal. A lógica (pagador, início da cobrança, tratamento de
  402/409/503, cancelamento, `usePaymentStatus`) passa para um hook `useCheckout(mode, purchaseId)` usado
  pela `CheckoutPage`; os passos viram componentes (`CheckoutPlanStep`, `CheckoutPackStep`,
  `CheckoutPayerStep`, `CheckoutMethodStep`, `CheckoutPaymentStep`).
- `Modal` e `useConfirm` deixam de ser usados em `payments/*`, `plans/PurchaseHistoryTable.tsx`,
  `plans/TokenPacksCard.tsx` e `pages/admin/PlanPage.tsx`. O kit continua com eles para outras telas.
- `contracts/ui.md`: o analista atualiza a seção "Diálogo de pagamento" para "Checkout em página" quando
  a implementação entrar (não é escopo deste design).

---

## 9. Acessibilidade

- **Foco ao trocar de passo**: o `h2` do passo (`#checkout-passo-titulo`, `tabIndex={-1}`) recebe o foco
  depois da renderização (`useEffect` na troca de `step`/estado do passo 4). Não use `autoFocus` em
  campos, porque o leitor de tela pularia o título. Exceção: depois de uma recusa do cartão, o foco vai
  para o campo do número.
- **Anúncio**: região `aria-live="polite"` `sr-only` com "Passo 3 de 4: Forma de pagamento". No passo 4,
  as mudanças de situação já são anunciadas pelos `Alert live` e pelo `role="status"` dos painéis.
- **Rolagem**: ao trocar de passo, `window.scrollTo({ top: <topo do stepper>, behavior })`, com
  `behavior = 'auto'` se `prefers-reduced-motion: reduce`.
- **Stepper**: `nav` + `ol`, `aria-current="step"` no atual, estado ("concluído", "não iniciado") em texto
  `sr-only`, botões só nos concluídos navegáveis.
- **Botão de envio fora do formulário**: o primário do rodapé usa `form="…"`; ele está no mesmo `Card`,
  então a ordem de tabulação é natural (campos → Voltar → Pagar).
- **Disabled com motivo**: todo primário desabilitado tem o motivo visível no passo (alerta ou texto), não
  só em `title`.
- **Contraste**: as combinações usadas já são do kit (`text-ink-3` #5d6683 sobre branco 5,7:1;
  `text-ava-700` sobre `ava-50` 7,4:1; branco sobre `ava-600` 6,6:1; `text-err` sobre `err-bg` 5,7:1).
- **Alvos de toque**: botões do kit com `pointer-coarse:min-h-11`; cartões de rádio com `min-h-11`;
  `summary` do resumo compacto `min-h-12`.
- **Movimento**: `animate-blink`, `animate-modal-fade` e as transições com `motion-reduce:*-none`.
- **Cor não é o único sinal**: o stepper usa ícone (check) e texto; os selos de status têm ícone e
  rótulo; as perdas têm ícone `x` e o título "Serão desligados".
- **Saída com envio em andamento**: "Voltar", stepper e `backTo` ficam desabilitados; `beforeunload` só
  enquanto `cardBusy || starting`.

---

## 10. Tokens e classes (do tema existente)

Nenhum token novo. Referência rápida do `@theme` em `frontend/src/index.css`:

| Uso | Classe |
|-----|--------|
| Fundo da página | branco (do `AdminLayout`) |
| Cartão | `Card` do kit: `rounded-2xl border border-gray-200 bg-white p-5 shadow-card` |
| Título de passo | `CardHeader`: `font-brand text-[17px] font-semibold tracking-[-0.01em] text-ink` |
| Texto | `text-[13px] text-ink-2`; nota `text-[12.5px] text-ink-3` |
| Valores | `font-ui-mono tabular-nums`; total `font-brand text-[26px] font-semibold tracking-[-0.02em]` |
| Seleção | `border-ava-500 bg-ava-50 shadow-[inset_0_0_0_1px_var(--color-ava-500)]` |
| Stepper concluído / atual | `bg-ava-600 text-white` / `border-2 border-ava-600 text-ava-700 shadow-[0_0_0_4px_var(--color-ava-100)]` |
| Foco | `focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600` |
| Sucesso / aviso / erro | `bg-ok-bg text-ok` · `bg-warn-bg text-warn` · `bg-err-bg text-err border-err-line` |
| Sombras | `shadow-card`, `shadow-ava` (primário) |
| Animações | `animate-blink` (pendente), `animate-modal-fade` (InlineConfirm), `animate-shimmer` (Skeleton) |
| Quebras | `md` 768 px (stepper completo, rádios em 3 colunas), `lg` 1024 px (resumo lateral) |

---

## 11. Critérios de aceite do design

1. Nenhum `Modal`, `ConfirmDialog` ou `useConfirm` nos fluxos de assinatura, tokens, troca de cartão,
   cancelamento de assinatura, cancelamento de pagamento e troca de plano.
2. "Assinar e pagar", "Pagar agora", "Ver pagamento", "Assinar", "Comprar" (tokens), "Ver PIX/boleto" e
   "Cancelar" (histórico) levam a `/admin/plan/checkout` com os parâmetros de §2.1.
3. Recarregar a página no passo 4 mostra o mesmo pagamento; o "Voltar" do navegador nos passos 1 a 3 volta
   um passo; depois da cobrança, o "Voltar" do navegador sai do wizard.
4. Os textos de `contracts/ui.md` aparecem iguais (PIX, boleto, recusa, confirmado, expirado, nota do cartão,
   pagamento indisponível).
5. Em 375 px: sem rolagem horizontal, rodapé com botões em largura total, resumo recolhível acima do passo.
6. Teclado: dá para completar o fluxo só com Tab/Shift+Tab/setas/Enter/Espaço, e o foco vai para o título
   de cada passo.
