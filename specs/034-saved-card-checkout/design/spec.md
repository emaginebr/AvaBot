# Design: cartão de crédito salvo

Feature 034 (cartão salvo). Este documento detalha o visual de [`contracts/ui.md`](../contracts/ui.md).
Textos, regras e privacidade seguem o contrato e a [`spec.md`](../spec.md). Onde este documento repete um
texto, ele é **o mesmo do contrato**, com acentuação e pontuação exatas.

- **Direção visual**: o *painel editorial-flat* do AvaBot, o mesmo do checkout da feature 032
  ([`032-asaas-payments/design/plan-wizard/spec.md`](../../032-asaas-payments/design/plan-wizard/spec.md)).
  São cartões brancos `rounded-2xl` com borda `gray-200`. Títulos usam `font-brand`, texto usa `font-ui` e
  números usam `font-ui-mono`, com acento `ava-*`. **Nenhum token, cor, fonte, sombra ou ícone novo.**
- **Stack**: React 19 + Vite 8 + Tailwind 4 (`@theme` em `frontend/src/index.css`), com o kit próprio em
  `frontend/src/components/admin/ui`. Não há shadcn: tudo se compõe com `Card`, `CardHeader`, `CardFooter`,
  `Checkbox`, `Alert`, `Button`, `InlineConfirm`, `Spinner` (via `Button loading`) e `AdminIcon`.
- **Mockup**: [`saved-card.html`](saved-card.html). Ele usa o Tailwind 4 pelo CDN com o mesmo `@theme`, então
  as classes do mockup valem direto no código.

---

## 1. Decisões

| # | Decisão | Motivo |
|---|---------|--------|
| D1 | O cartão salvo aparece como um **bloco selecionado** dentro do conteúdo da forma "Cartão de crédito", com o mesmo visual de seleção do `PaymentMethodPicker` (`border-ava-500 bg-ava-50` + anel interno). Não é um segundo grupo de rádios. | Há no máximo um cartão salvo. A alternativa ("outro cartão") é uma troca de modo, e o link deixa isso claro sem criar uma escolha dupla. |
| D2 | A troca entre o cartão salvo e o formulário usa **botões `ghost` `size="sm"`** com `aria-controls`. Não são `<a>`. | Os botões não navegam, só trocam o conteúdo. O visual fica de link (`text-ava-700`), e o alvo de toque é de 44 px. |
| D3 | A bandeira aparece **por texto** ("Mastercard"), num ícone `card` neutro. Não há logo de bandeira. | Não precisa de ativo de marca de terceiros nem de token novo, e a cor não carrega informação. A bandeira já é texto em todo o painel (`cardBrandName`, `formatCardSummary`). |
| D4 | O botão de pagar com o cartão salvo fica no **rodapé do passo 3** ("Forma de pagamento"), no mesmo lugar do "Pagar R$ …" de hoje, com `icon="lock"`. | É a "etapa de pagamento" do contrato no wizard da 032: o pedido já foi revisto no resumo lateral, e a confirmação é esse único clique (FR-006, SC-001). |
| D5 | A caixa "Salvar" usa o **`Checkbox` do kit** (pílula), no fim do `CreditCardForm`, depois de "Dados do titular". A nota de segurança fica logo abaixo, como texto ligado por `aria-describedby`. | O usuário decide salvar depois de ver os dados. A nota explica o que a caixa faz, então fica colada nela. |
| D6 | O aviso de substituição é um **`Alert tone="warn"`** que aparece abaixo da caixa só quando ela está marcada. | O aviso é anunciado (`live`) no momento da escolha e não depende só de cor (tem ícone e texto). |
| D7 | Em "Minha conta", o cartão **"Forma de pagamento"** ocupa a largura toda (`lg:col-span-2`), entre "Alterar senha" e "Assistentes de IA (MCP)". | É uma linha só (cartão + ação). Em meia largura, ao lado de nada, deixaria um buraco no grid de 2 colunas. |
| D8 | "Remover cartão" abre um **`InlineConfirm` `tone="danger"`** que toma o lugar da linha de ação. Não há modal. | Mesmo padrão do "Cancelar pagamento" da 032 (D8 de lá). |
| D9 | `••••` é sempre **decorativo** para leitor de tela: `<span aria-hidden="true">••••</span><span class="sr-only">final</span>`. | Lido em voz, o texto fica "Mastercard final 8275", e não "marcador marcador…". O nome acessível do botão continua começando pelo texto visível ("Pagar R$ 24,75 com Mastercard…"), o que atende o critério *label in name*. |

---

## 2. Formatação comum

- **Rótulo do cartão salvo**: `{Bandeira} •••• {final}`, por exemplo "Mastercard •••• 8275".
  - Bandeira: `CARD_BRAND_LABELS[brand]` quando a chave for conhecida ("American Express", "Diners Club").
    Senão, `cardBrandName(brand)`. Sem bandeira, use "Cartão".
  - Entre a bandeira e os pontos vai um espaço normal. Entre os pontos e o final vai `&nbsp;`, para o
    final não quebrar sozinho na linha.
  - Final em `font-ui-mono tabular-nums`.
- **Sugestão para o dev**: um componente de apresentação `SavedCardLabel` (ou um helper
  `savedCardText(brand, last4)` para strings) que já aplica D9. Ele serve para todos os lugares abaixo,
  inclusive dentro de botões.
- **Data**: `dd/MM/yyyy` (`formatDateOnly` ou `toLocaleDateString('pt-BR')`), em `font-ui-mono tabular-nums`.

---

## 3. `CreditCardForm` (mudanças)

### 3.1 Props novas (só apresentação; o dev define os nomes finais)

| Prop | Tipo | Uso |
|------|------|-----|
| `showSaveOption` | `boolean` (padrão `false`) | Mostra a caixa "Salvar". O checkout e a troca de cartão passam `true`. |
| `saveCard` / `onSaveCardChange` | `boolean` / `(v: boolean) => void` | Caixa controlada por quem usa, porque o envio precisa do valor e a recusa a desmarca. |
| `replacesCard` | `{ brand: string \| null; last4: string } \| null` | Cartão já salvo, para o aviso de substituição. |

O envio continua igual (`onSubmit(card, holder) → CardSubmitOutcome`). O `saveCard` vai junto na
requisição montada por quem usa o formulário, e a limpeza dos campos não muda.

### 3.2 Layout

A ordem dentro do `<form>` fica assim:

1. Número, nome impresso, validade e CVV (como hoje).
2. `fieldset` "Dados do titular" (como hoje).
3. **Bloco "Salvar"** (novo), separado por um filete: `border-t border-gray-100 pt-3.5`, com
   `flex flex-col gap-2.5`:
   - `Checkbox` do kit:
     - `id="{idPrefix}-salvar"` e `checked={saveCard}`;
     - `aria-describedby="{idPrefix}-salvar-nota"`, e também o id do aviso quando ele estiver visível;
     - `label`: **"Salvar este cartão para as próximas compras"**;
     - desmarcada por padrão, a cada montagem.
   - **Nota de segurança** (fixa, aparece sempre junto da caixa):
     `<p id="{idPrefix}-salvar-nota" class="m-0 flex items-start gap-2 text-[12.5px] text-ink-3">` com
     `AdminIcon name="lock"` (`mt-px h-3.5 w-3.5 flex-none text-ink-3`) e o texto:
     **"Guardamos só uma referência segura do Asaas, a bandeira e o final. O número e o código de segurança não ficam no AvaBot."**
   - **Aviso de substituição**: só com `saveCard && replacesCard`.
     `Alert tone="warn" live` com `id="{idPrefix}-salvar-aviso"` e o texto
     **"Este cartão vai substituir o {Bandeira} •••• {final} salvo."**, por exemplo
     "Este cartão vai substituir o Visa •••• 2220 salvo.".
4. Se `!hideSubmit`, a nota e o botão internos de hoje (sem mudança).

- **A nota do topo do passo** ("Os dados do cartão são enviados com segurança para o processamento e não
  ficam guardados no AvaBot.") **continua** como está. Ela fala do número e do CVV, e isso segue verdadeiro.
- **Estados da caixa**:
  - padrão: `border-gray-200`;
  - hover: `border-ava-200`;
  - marcada: `border-ava-300 bg-ava-50` (já é o padrão do `Checkbox`);
  - foco: anel `outline-ava-600`;
  - desabilitada durante o envio: o `<input disabled>`, com `opacity-50` no rótulo (`has-disabled:opacity-50 has-disabled:cursor-not-allowed` no `label`).
- **Recusa**: quem usa o formulário desmarca a caixa (`onSaveCardChange(false)`). Isso cumpre "com o formulário aberto e a caixa 'Salvar' desmarcada".

---

## 4. `SavedCardOption` (novo)

Componente de apresentação em `components/admin/payments/SavedCardOption.tsx`. Ele mostra o cartão salvo
selecionado e o botão para trocar de modo.

### 4.1 Props

| Prop | Tipo | Uso |
|------|------|-----|
| `card` | `{ brand: string \| null; last4: string }` | Cartão salvo (`SavedCardInfo`). |
| `onUseOther` | `() => void` | "Usar outro cartão". |
| `disabled` | `boolean` | Durante o envio. |
| `controlsId` | `string` | id da região do formulário (para `aria-controls`). |

### 4.2 Modo "cartão salvo" (padrão quando há cartão salvo)

Dentro do bloco da forma `credit_card` do passo 3 (`role="group"`, `mt-4 border-t border-gray-100 pt-4`):

```
┌───────────────────────────────────────────────────────────────────┐
│ [▭]  Mastercard •••• 8275                    (✓)                  │  ← bloco selecionado
│      Cartão salvo na sua conta                                     │
└───────────────────────────────────────────────────────────────────┘
  Usar outro cartão                                                    ← Button ghost sm
```

- **Bloco**: `div` com `flex items-center gap-3 rounded-xl border border-ava-500 bg-ava-50 p-3.5 shadow-[inset_0_0_0_1px_var(--color-ava-500)]`.
  - Ícone: `span aria-hidden` com `grid h-9 w-9 flex-none place-items-center rounded-[10px] bg-white text-ava-700` e `AdminIcon name="card"` (`h-[18px] w-[18px]`).
  - Texto (`min-w-0 flex-1`):
    - `<b class="block text-[13.5px] font-semibold text-ink">` com o rótulo (§2);
    - `<span class="mt-0.5 block text-[12.5px] text-ink-2">` com **"Cartão salvo na sua conta"**.
  - Marca de seleção: `span` com `grid h-[22px] w-[22px] flex-none place-items-center rounded-full bg-ava-600 text-white`, `AdminIcon name="check"` (`h-3.5 w-3.5`) e `<span class="sr-only">Selecionado</span>`.
    A seleção não depende só de cor: há o ícone e o texto sr-only.
- **"Usar outro cartão"**: `Button variant="ghost" size="sm" icon="plus"`, com `className="mt-2 -ml-2 self-start"`,
  `aria-expanded={false}` e `aria-controls={controlsId}`. Ao clicar, abre o formulário (§4.3) e o foco vai para o
  campo "Número do cartão".
- **Sem formulário do cartão**: o `CreditCardForm` não é montado. Por isso, "Dados do titular" também some
  ("a etapa de dados do titular do cartão é pulada"). Os dados de pagador do passo 2 não mudam.
- **A nota do topo** ("Os dados do cartão são enviados…") **não aparece** no modo cartão salvo, porque
  não há dados digitados.

### 4.3 Modo "outro cartão" (com cartão salvo)

- No topo do bloco da forma, há uma linha `flex flex-wrap items-center justify-between gap-2 mb-3.5`:
  - à esquerda, `<p class="m-0 text-[13.5px] font-semibold text-ink">Novo cartão</p>`;
  - à direita, `Button variant="ghost" size="sm" icon="back"` com **"Usar o cartão salvo"**,
    `aria-expanded={true}` e `aria-controls={controlsId}`. Ao clicar, desmonta o formulário (os campos
    somem, como na 032) e o foco volta para o botão "Usar outro cartão".
- Abaixo dela, a nota do topo da 032 e o `CreditCardForm` com `showSaveOption` e
  `replacesCard={savedCard}`, envolvidos em `<div id={controlsId}>`.
- Sem cartão salvo, o bloco é o de hoje, sem a linha "Novo cartão / Usar o cartão salvo".

### 4.4 Botão primário do rodapé (passo 3)

| Situação | Texto | Ícone | Tipo |
|----------|-------|-------|------|
| Cartão salvo selecionado | **"Pagar R$ 24,75 com Mastercard •••• 8275"** (`Pagar {valor} com {rótulo}`) | `lock` | `type="button"`, `onClick` → cobrança com `useSavedCard: true` |
| Outro cartão | "Pagar R$ 24,75" (como hoje) | `lock` | `type="submit" form="checkout-cartao-form"` |
| PIX / boleto | como hoje | `qr` / `file` | como hoje |

- `Button variant="primary" size="lg"`.
- **Texto longo no celular**: o rodapé já empilha os botões em largura total (`max-md`). Para não quebrar
  feio, o botão recebe `whitespace-normal text-center` só nesta variante. O texto pode ir para duas linhas,
  e a altura mínima continua 44 px.

### 4.5 Estado de envio

- O primário fica com `loading` (spinner do kit no lugar do ícone, `disabled`, `aria-busy`). O texto
  **não muda**, para manter o valor e o cartão visíveis durante o envio.
- Ficam desabilitados, também: "Usar outro cartão", o `PaymentMethodPicker` (`fieldset disabled`, como hoje),
  "Voltar" e o stepper.
- **Clique duplo**: a trava síncrona (`ref`) de quem chama impede a segunda cobrança. O `disabled` visual
  sozinho não basta (SC-003).
- `beforeunload` fica ativo enquanto houver envio (como `cardBusy` hoje).

### 4.6 Recusa do cartão salvo

- No mesmo lugar dos erros de hoje (entre o seletor e o conteúdo da forma), aparece
  `Alert tone="err" live` com **"O cartão salvo foi recusado. Use outro cartão."**, sem ação.
- Ao mesmo tempo:
  - abre o modo "outro cartão" (§4.3);
  - a caixa "Salvar" fica desmarcada;
  - o foco vai para "Número do cartão".
- O cartão continua salvo, então a linha "Usar o cartão salvo" continua visível no formulário.
- Trocar a forma de pagamento, ou voltar para o cartão salvo, limpa o alerta (regra de hoje: trocar de
  forma limpa o erro).
- O `Alert` usa o tom `err`: `border-err-line bg-err-bg text-[#8a1a12]`, ícone `x`, contraste de 8,2:1.

### 4.7 Depois da compra

O toast aparece na conclusão (passo 4, `paid`). O texto vem de `cardSavedMessage`:

| Caso | Chamada | Texto |
|------|---------|-------|
| Cartão salvo | `toast.success` | "Cartão salvo para as próximas compras." |
| Provedor não salvou | `toast.warning` | "Não foi possível salvar o cartão. A compra foi concluída normalmente." |

### 4.8 Troca de cartão da assinatura (`/admin/plan/cartao`)

- Mesmo `SavedCardOption` dentro do `Card` "Cartão novo".
- Com cartão salvo selecionado, o primário do rodapé fica assim:
  - texto: **"Usar Mastercard •••• 8275 na assinatura"**;
  - `icon="lock"`, `size="lg"`, `type="button"`.
- Com o formulário aberto, o primário continua "Salvar cartão" (como hoje), e a caixa "Salvar este cartão…" aparece.
- Recusa: o mesmo alerta de §4.6, no lugar do `cardError` de hoje (acima do conteúdo).
- Sucesso: segue o de hoje, toast "Cartão atualizado: Mastercard final 8275." e volta para `/admin/plan`.
- A linha "Cartão atual" do resumo lateral não muda.

### 4.9 Quem não é dono

O `SavedCardOption` não é montado (FR-009). O checkout de quem não é dono já é bloqueado pela guarda da 032.

---

## 5. "Minha conta": cartão "Forma de pagamento"

### 5.1 Posição e cabeçalho

- No grid de `AccountPage`, depois de "Alterar senha" e antes de "Assistentes de IA (MCP)":
  `Card as="section" aria-labelledby="conta-cartao-titulo" className="lg:col-span-2"`.
- `CardHeader`:
  - `titleId="conta-cartao-titulo"`, `titleFocusable`, `icon="card"`;
  - título **"Forma de pagamento"**;
  - subtítulo **"Cartão de crédito usado nas compras de planos e tokens."**.
- Sugestão para a descrição do `PageHeader`: **"Seus dados de acesso, sua senha e a forma de pagamento."**

### 5.2 Com cartão salvo

```
┌──────────────────────────────────────────────────────────────────────────┐
│ [▭] Forma de pagamento                                                   │
│     Cartão de crédito usado nas compras de planos e tokens.              │
│ ┌──────────────────────────────────────────────────────────────────────┐ │
│ │ [▭]  Mastercard •••• 8275                         [ Remover cartão ] │ │
│ │      Salvo em 09/12/2026                                             │ │
│ └──────────────────────────────────────────────────────────────────────┘ │
└──────────────────────────────────────────────────────────────────────────┘
```

- Linha: `flex flex-wrap items-center gap-3 rounded-xl border border-gray-200 p-3.5`.
  - Ícone: `grid h-9 w-9 flex-none place-items-center rounded-[10px] bg-ava-50 text-ava-700` com `card`.
  - Texto (`min-w-0 flex-[1_1_200px]`):
    - `<p class="m-0 text-[13.5px] font-semibold text-ink">` com o rótulo (§2);
    - `<p class="m-0 mt-0.5 text-[12.5px] text-ink-3">` com **"Salvo em "** e a data em `font-ui-mono tabular-nums`.
  - Ação: `Button variant="dangerGhost" size="sm" icon="trash"` **"Remover cartão"**:
    - `id="conta-cartao-remover"`, `aria-expanded={false}`, `aria-controls="conta-cartao-confirmar"`;
    - no celular, `max-md:w-full`.

### 5.3 Confirmação (`InlineConfirm`)

Ao clicar em "Remover cartão", a linha de ação some e o `InlineConfirm` abre logo abaixo da linha do cartão
(`className="mt-3.5"`). A linha do cartão continua visível, para o usuário ver o que vai remover.

| Prop | Valor |
|------|-------|
| `id` | `conta-cartao-confirmar` |
| `title` | **"Remover o cartão salvo?"** |
| `children` | **"As assinaturas já ativas continuam cobrando no cartão delas."** |
| `tone` | `danger` |
| `icon` | `trash` |
| `confirmLabel` | **"Remover"** |
| `cancelLabel` | **"Cancelar"** |
| `loading` | durante o `DELETE` |
| `returnFocusId` | `conta-cartao-remover` |

O texto do contrato, "Remover o cartão salvo? As assinaturas já ativas continuam cobrando no cartão delas.",
fica dividido entre o título (pergunta) e o corpo (consequência). Lidos em sequência, formam a mesma frase.

- Escape ou "Cancelar" fecham a confirmação, e o foco volta para "Remover cartão" (o kit já faz isso).
- **Sucesso**:
  - toast `toast.success("Cartão removido.")`;
  - o cartão passa ao estado vazio (§5.4);
  - o foco vai para o título "Forma de pagamento" (`titleFocusable`), porque o botão que abriu não existe mais.
- **Erro**: o `InlineConfirm` continua aberto e um `Alert tone="err" live` aparece acima dele com a mensagem da
  API, ou **"Não foi possível remover o cartão."**.

### 5.4 Sem cartão salvo

- Bloco vazio:
  - `div` com `flex items-start gap-3 rounded-xl border border-dashed border-gray-200 bg-gray-50 p-3.5`;
  - ícone `card` em `h-[18px] w-[18px] text-ink-3` (`aria-hidden`);
  - `<p class="m-0 text-[13px] text-ink-2">` com **"Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito."**.
- Não há botão de adicionar cartão: o cartão só se salva numa compra (US1).

### 5.5 Carregando e erro

- Carregando: `Skeleton` com a altura da linha (`h-[66px] rounded-xl`) e `aria-busy` no cartão.
- Erro ao carregar: `Alert tone="err"` com **"Não foi possível carregar a forma de pagamento."** e a ação
  `Button size="sm" icon="refresh"` **"Tentar de novo"**.

---

## 6. Acessibilidade

- **Contraste** (todas as combinações já são do kit):
  - `text-ink` sobre `ava-50`: 16,4:1;
  - `text-ink-2` sobre `ava-50`: 7,3:1;
  - `text-ink-3` sobre branco: 5,7:1, e sobre `gray-50`: 5,4:1;
  - `text-ava-700` (link) sobre branco: 8,2:1;
  - `text-err` sobre branco (`dangerGhost`): 6,6:1;
  - aviso `#6b3f00` sobre `warn-bg`: 8,2:1;
  - branco sobre `ava-600`: 6,6:1.
- **Alvos**: botões do kit com `pointer-coarse:min-h-11`, e `Checkbox` com `min-h-11`.
- **Foco visível**: `outline-2 outline-offset-2 outline-ava-600` em botões e na caixa (`has-focus-visible`).
- **Foco nas trocas de modo**:
  - "Usar outro cartão" leva o foco para "Número do cartão";
  - "Usar o cartão salvo" leva o foco para "Usar outro cartão";
  - a recusa leva o foco para "Número do cartão";
  - remover leva o foco para o título do cartão.
- **Anúncios**:
  - o alerta de recusa e o aviso de substituição são `Alert live` (`alert` e `status`);
  - o toast do sonner anuncia o resultado da remoção.
- **Leitor de tela**: `••••` fica `aria-hidden`, com "final" em `sr-only` (D9). "Selecionado" fica em
  `sr-only` no bloco do cartão salvo.
- **Cor não é o único sinal**: a seleção tem o check e o texto; o aviso e a recusa têm ícone e texto; o
  "Remover" tem ícone `trash` e rótulo.
- **Movimento**: o `InlineConfirm` usa `animate-modal-fade motion-reduce:animate-none`. O spinner tem
  `motion-reduce:animate-none`.
- **Privacidade**: nada do cartão em estado global, URL, storage ou console. O cartão salvo exibido é só
  `brand`, `last4` e `createdAt` (o token nunca chega ao navegador).

---

## 7. Tokens e classes usados

Nenhum token novo. Todos vêm do `@theme` de `frontend/src/index.css`.

| Uso | Classes |
|-----|---------|
| Bloco selecionado | `rounded-xl border border-ava-500 bg-ava-50 p-3.5 shadow-[inset_0_0_0_1px_var(--color-ava-500)]` |
| Ícone do cartão | `grid h-9 w-9 place-items-center rounded-[10px] bg-white text-ava-700` (selecionado) · `bg-ava-50 text-ava-700` (Minha conta) |
| Check de seleção | `grid h-[22px] w-[22px] place-items-center rounded-full bg-ava-600 text-white` |
| Rótulo do cartão | `text-[13.5px] font-semibold text-ink`, final em `font-ui-mono tabular-nums` |
| Texto auxiliar | `text-[12.5px] text-ink-2` (checkout) · `text-[12.5px] text-ink-3` (data, nota) |
| Bloco vazio | `rounded-xl border border-dashed border-gray-200 bg-gray-50 p-3.5` |
| Separador do "Salvar" | `border-t border-gray-100 pt-3.5` |
| Botões | `Button` do kit: `primary lg` (pagar), `ghost sm` (trocar modo), `dangerGhost sm` (remover) |

---

## 8. Critérios de aceite do design

1. Os textos de `contracts/ui.md` aparecem iguais:
   - "Salvar este cartão para as próximas compras";
   - a nota "Guardamos só uma referência segura do Asaas, a bandeira e o final. O número e o código de segurança não ficam no AvaBot.";
   - o aviso "Este cartão vai substituir o {Bandeira} •••• {final} salvo.";
   - os botões "Usar outro cartão" e "Usar o cartão salvo";
   - "Pagar {valor} com {Bandeira} •••• {final}" e "Usar {Bandeira} •••• {final} na assinatura";
   - "O cartão salvo foi recusado. Use outro cartão.";
   - "Salvo em {dd/MM/yyyy}";
   - "Remover cartão";
   - a confirmação, "Remover" / "Cancelar";
   - "Cartão removido.";
   - o estado vazio.
2. A caixa "Salvar" começa desmarcada em toda montagem do formulário e é desmarcada depois de uma recusa.
3. Com cartão salvo, o passo 3 com "Cartão de crédito" não mostra nenhum campo de cartão nem de titular até
   o clique em "Usar outro cartão".
4. Nenhum `Modal`, `ConfirmDialog` ou `useConfirm` na remoção do cartão.
5. Em 375 px:
   - não há rolagem horizontal;
   - o botão "Pagar … com …" ocupa a largura toda e pode quebrar em duas linhas;
   - "Remover cartão" ocupa a largura toda.
6. Só com o teclado, dá para alternar entre cartão salvo e formulário, pagar, remover e cancelar a remoção.
