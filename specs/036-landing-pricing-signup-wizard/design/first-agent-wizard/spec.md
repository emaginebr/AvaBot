# Wizard "Crie seu agente": especificação

Mockup: [`index.html`](index.html) (desktop e celular). Rotas, textos e regras:
[`contracts/ui.md`](../../contracts/ui.md) e [`research.md`](../../research.md) R5 a R7.

- **Direção**: o painel *editorial-flat* da `PlanPage` e do checkout (feature 032): cartões brancos
  `rounded-2xl`, títulos `font-brand`, texto `font-ui`, acento `ava-*`. Nada novo em cor, fonte ou
  sombra.
- **Fundo**: o mesmo degradê suave do `PageHeader`, `bg-[linear-gradient(180deg,var(--color-ava-50),#fff_280px)]`.

## 1. Layout em foco: `FocusLayout` (novo, `components/admin/onboarding/`)

Usado por `/admin/comecar` e pelo `CheckoutPage` quando `origem=primeiro-agente`. Não tem o menu
lateral, o seletor de agente nem o topo do `AdminLayout`.

| Parte | Detalhes |
|-------|----------|
| `FocusTopBar` | `sticky top-0 h-16 border-b border-gray-100 bg-white/90 backdrop-blur-lg`, conteúdo `max-w-6xl` |
| Logo | `BrandLogo size="sm" tone="dark"`. Não é link: sair do wizard só pelo "Sair" |
| `WizardStepper` | no centro, a partir de `md`; abaixo de `md`, vira texto + barra numa 2ª linha do topo |
| "Sair" | botão terciário com ícone `logout`, `min-h-11`. Faz logout e vai a `/login` (contrato: "Sair") |
| `WizardActionBar` | `sticky bottom-0 border-t bg-white/95 backdrop-blur`, com o resumo à esquerda e as ações à direita |

**Por que o "Sair" faz logout**: sem agente, o painel inteiro redireciona ao wizard. Um "Fechar" só
voltaria para cá.

### `WizardStepper`

| Prop | Tipo |
|------|------|
| `current` | `1 \| 2 \| 3` |
| `done` | `number[]` |
| `paymentSkipped` | `boolean` (o Gratuito está selecionado) |

**Etapas**: "Dados básicos", "Selecionar plano", "Pagamento".

| Estado | Círculo (28 px) | Rótulo |
|--------|-----------------|--------|
| concluída | `bg-ok text-white` com check | `text-ink font-medium` |
| atual | `border-2 border-ava-600 shadow-[0_0_0_4px_var(--color-ava-100)]` + número | `text-ink font-semibold`, `aria-current="step"` |
| futura | `border-gray-300` + número | `text-ink-3` |
| Pagamento pulado | `border-dashed border-gray-300` | "Pagamento" + 2ª linha "Grátis: sem pagamento" em `text-ok` |

- **Ligação**: entre as etapas, uma linha `h-0.5 w-10`, `bg-ok` quando a anterior está concluída.
- **Leitor de tela**: o rótulo tem um sufixo `sr-only` (", concluída", ", etapa atual", ", não é
  necessária", ", não iniciada").
- **Celular**: "Etapa n de 3" (`text-[12px] text-ink-3`), o nome da etapa em `font-brand 15px` e uma barra
  de 3 segmentos (concluída `bg-ok`, atual `bg-ava-600`, pulada tracejada). A barra é `aria-hidden`.
- **Não é navegação**: as etapas não são clicáveis. Voltar é pelo botão "Voltar".

## 2. Etapa 1: Dados básicos

- **Coluna**: `max-w-[620px]`, centralizada.
- **Título**: `h1` "Crie seu agente" (`font-brand 28/32px`), que recebe o foco ao abrir a etapa.
- **Lead**: "Comece pelo básico. Instruções, base de conhecimento e canais você configura depois, no
  painel."

**Campos** (num cartão `rounded-2xl border-gray-200 p-5 md:p-6`):

| Campo | Controle | Regras |
|-------|----------|--------|
| "Nome do agente" * | `input`, `h-11`, com foco inicial | obrigatório, com os limites do `AgentForm`; erro "Informe o nome do agente." |
| "Descrição" (opcional) | `textarea rows=2` + contador `n/{limite}` em `font-ui-mono` | o limite do `AgentForm` |
| "Imagem" (opcional) | `radiogroup` de quadros de 88 px: "Padrão" + as imagens prontas do `GET` de presets (feature 030) | padrão selecionado |

**Imagem no Gratuito**: o Gratuito não inclui "Nome e imagem" (`customBranding`), e o
`AgentImageField` mostra a imagem padrão nesse caso, mas guarda a escolha. O wizard faz o mesmo e avisa:
"A imagem escolhida aparece a partir do plano Basic. No Gratuito, o agente usa a imagem padrão." O
preset é gravado logo depois do `POST /agents`, pelo mesmo endpoint de presets. Uma falha nessa gravação
não bloqueia o wizard: mostra um toast de aviso e segue.

**Barra de ação**: "Continuar" (primário, ícone de seta; largura total no celular).
1. Valida o formulário. No erro, o foco vai ao 1º campo inválido.
2. Chama `POST /agents` sem `planKey`; durante a chamada, o botão fica com o spinner e diz
   "Criando agente…".
3. Seleciona o agente criado como ativo e vai para a etapa 2 (`?etapa=plano`).

**Erro de criação**: um `FormAlert` acima do cartão (`role="alert"`, com o foco), com "Não foi possível
criar o agente." + a mensagem do servidor + "Tentar de novo".

**Agente já criado** (voltou da etapa 2):
- a faixa `ok` "Agente criado no Gratuito. Nome e descrição você edita depois, no painel.";
- os dados ficam só para leitura num `dl` (avatar, nome, descrição) e a nota "Editar depois no painel";
- "Continuar" só avança.

## 3. Etapa 2: Selecionar plano

- **Largura**: `max-w-6xl`, para caber os 6 cartões.
- **Cabeçalho**: à esquerda, `h1` "Escolha o plano" e o lead "Para o agente **{nome}**. Você pode trocar
  de plano quando quiser."; à direita, o `CycleToggle` com "economize X%".
- **Cartões**: `PlanCards mode="select"` (ver [`../pricing/spec.md`](../pricing/spec.md)), no
  `role="radiogroup"` ligado ao título.
- **Pré-seleção**: o `avabot.signupPlan`, se o plano estiver ativo no catálogo (e o ciclo dele); senão,
  o Gratuito. O cartão pré-selecionado mostra o selo "Escolhido no site" até a pessoa trocar.
- **Celular**: o carrossel começa no cartão selecionado, e "Plano X de 6" fica abaixo.

**Barra de ação**:

| Seleção | Resumo (`aria-live="polite"`) | Botões |
|---------|-------------------------------|--------|
| Pago | "**{Plano}** · {mensal\|anual} · R$ {preço}/mês" (`formatReferencePrice`) | "Voltar" (secundário) + "Ir para o pagamento" (primário, ícone `card`) |
| Gratuito | "**Gratuito** · sem pagamento" | "Voltar" + "Concluir" (primário, ícone `check`) |

- **"Concluir"**: limpa o `avabot.signupPlan` e vai a `/admin` com o toast "Agente {nome} criado!".
- **"Ir para o pagamento"**: navega a `checkoutUrl({ tipo: 'assinatura', agente, plano, ciclo, origem:
  'primeiro-agente' })`.
- **"Voltar"**: vai à etapa 1, que já está só para leitura.
- **Stepper**: ao selecionar o Gratuito, ele mostra a etapa 3 como pulada ("Grátis: sem pagamento").

**Carregando ou erro do catálogo**: os estados do `PlanCards`. Os botões ficam desabilitados até os
planos carregarem.

## 4. Etapa 3: Pagamento (`CheckoutPage` com `origem=primeiro-agente`)

Só o cabeçalho muda. Todo o resto é o checkout da feature 032 (e 034/035): stepper de 4 passos, resumo
lateral, PIX, boleto, cartão, cartão salvo e "Salvar este cartão".

| Parte | Origem comum | `primeiro-agente` |
|-------|--------------|-------------------|
| Moldura | `AdminLayout` (menu lateral) | `FocusLayout` (topo com o `WizardStepper` em `current=3`, `done=[1,2]`) |
| Cabeçalho | `PageHeader` com o selo do agente ativo e o link "Plano" | compacto: link "Voltar aos planos", `h1` "Pagamento do plano {Plano} ({ciclo})" e o lead "Agente **{nome}** · pagamento no próprio painel, sem abrir outra página." |
| "Voltar" no passo 1 do checkout | `/admin/plan` | `/admin/comecar?etapa=plano` |
| Concluído (cartão) | "Concluir" → origem | "Ir para o painel" → limpa o `avabot.signupPlan` → `/admin` com o toast "Tudo pronto! Seu plano {Plano} está ativo." |
| PIX ou boleto pendente | "Ir para o plano" | "Ir para o painel" → limpa o `avabot.signupPlan` → `/admin` (o plano aparece "Aguardando pagamento") |

- **Dois steppers**: o stepper do checkout (Plano, Pagador, Forma, Pagamento) fica dentro da etapa 3 do
  wizard. São níveis diferentes: o topo diz "onde estou na criação do agente" e o cartão diz "onde estou
  no pagamento".
- **Rótulos iguais**: o passo 4 do checkout também se chama "Pagamento". Não há colisão, porque o topo
  usa a fonte `13px` sem cartão e o checkout fica num cartão `rounded-2xl`.

## 5. Navegação e regras

- **Entrada**: `/admin/comecar` e `?etapa=plano`. O `AdminLayout` redireciona para cá quando a lista de
  agentes vem vazia, exceto em `/admin/account`.
- **Conta com agentes**: quem já tem agente e abre `/admin/comecar` volta a `/admin`. A exceção é a
  etapa 2 do agente que acabou de ser criado: o wizard guarda o `agentId` em `sessionStorage`
  (`avabot.firstAgentId`) para reconhecer o próprio fluxo.
- **Recarregar**: na etapa 2, recarregar mantém a etapa (o agente existe e o id está no
  `sessionStorage`).
- **Foco**: a cada troca de etapa, o foco vai ao `h1`.
- **Movimento**: sem animações entre as etapas; o `prefers-reduced-motion` não precisa de tratamento
  extra.

## 6. Celular (390 px)

- **Topo**: logo + "Sair" (64 px) e, abaixo, "Etapa n de 3" + o nome + a barra (≈ 64 px).
- **Barra de ação**: fixa. Na etapa 1, o botão ocupa a largura toda. Na etapa 2, o resumo fica acima e os
  botões "Voltar" e "Ir para o pagamento" lado a lado (o primário com `flex-1`).
- **Espaço**: o `main` tem `pb-28`, para a barra fixa não cobrir o último campo.
