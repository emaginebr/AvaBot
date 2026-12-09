# Design: feature 036 (página principal com preços, cadastro com confirmação e wizard do 1º agente)

T001 do [`tasks.md`](../tasks.md). Contrato de rotas, estados e textos: [`contracts/ui.md`](../contracts/ui.md).
Autor: `ux-designer`. Quem implementa: `frontend-react-developer` (T010–T013, T020, T023).

- **Stack**: Vite 8 + React 19 + Tailwind 4, com `@theme` em `frontend/src/index.css`. Não há
  `tailwind.config` nem shadcn. Os componentes seguem o kit `components/admin/ui` e `components/auth`.
- **Mockups**: HTML com o Tailwind 4 pelo CDN e o mesmo `@theme` do projeto. As classes valem direto no
  React. Abrem com duplo clique, sem servidor.

## Artefatos

| Caminho | O que é |
|---------|---------|
| [`landing/index.html`](landing/index.html) | Página principal reduzida. Responsiva (abra a 1366 e a 390), com o medidor de `scrollHeight` no canto. `?precos=loading` e `?precos=error` mostram os estados dos preços |
| [`landing/spec.md`](landing/spec.md) | Seções, componentes, textos, alturas e checklist de acessibilidade |
| [`pricing/index.html`](pricing/index.html) | `PlanCards`: mensal, anual, modo wizard, carregando, erro e celular (carrossel) |
| [`pricing/plan-cards.js`](pricing/plan-cards.js) | As classes exatas de cada cartão (é do mockup, não é código de produção) |
| [`pricing/spec.md`](pricing/spec.md) | Props, modos, ciclo, estados, layout responsivo e testes |
| [`verify-email/index.html`](verify-email/index.html) | `/register` (etapa 1, plano escolhido, e-mail já cadastrado) e `/confirmar-email` (estados C a H) |
| [`verify-email/spec.md`](verify-email/spec.md) | `SignupStepIndicator`, `ChosenPlanBadge`, `CodeInput`, `ResendCodeButton`, `ChangeEmailInline` |
| [`first-agent-wizard/index.html`](first-agent-wizard/index.html) | Wizard "Crie seu agente": etapas 1, 2 e 3, desktop e celular |
| [`first-agent-wizard/spec.md`](first-agent-wizard/spec.md) | `FocusLayout`, `WizardStepper`, `WizardActionBar`, as etapas e o cabeçalho do checkout `primeiro-agente` |
| [`tokens.css`](tokens.css) | Tokens. Nada novo; só as cores de canal, opcionais, que já existiam soltas nos demos |

## Decisões principais

1. **Mesma identidade.**
   - **Página principal**: Instrument Serif + DM Sans.
   - **Cadastro, confirmação e wizard**: Bricolage + Geist, os mesmos do painel e do login.
   - **Cores**: paleta `ava-*` e semânticas `ink`/`ok`/`warn`/`err`. Nenhuma cor, fonte ou sombra nova.
2. **Página mais curta sem perder conteúdo.**
   - **Espaçamento**: as seções vão de `py-24/32` a `py-8 md:py-10`.
   - **Seções**:
     - abertura numa tela só (retrato de 300 px no desktop; sem retrato no celular);
     - WhatsApp e Telegram numa seção só, com abas;
     - recursos em grade de 6 cartões curtos;
     - personalização lado a lado, com a prévia enxuta;
     - CTA final e rodapé num bloco só.
   - **Selos**: os selos de seção saem; fica só o da abertura.
3. **Demos reaproveitados.** O `WhatsappDemo`/`TelegramDemo` ganha `variant="compact"`, que renderiza só o
   "celular" em moldura menor (296 px, era 580). O roteiro animado continua.
4. **Abas de canal**:
   - **Padrão**: o APG de abas (setas, `aria-selected`, `tabpanel` com a lista).
   - **Telegram ativo**: usa `ava-700`, e não o azul do Telegram, porque branco sobre `#1b92d1` dá só
     3,4:1.
5. **`PlanCards` compartilhado.**
   - **Base**: compõe o `PlanCard` do painel, com o mesmo visual.
   - **Modos**: `start` (página principal, botão "Começar com {Plano}") e `select` (wizard, rádio).
   - **Selo sobre a borda**: o "Recomendado" e o "Escolhido no site" ficam sobre a borda do cartão (~32 px
     a menos por cartão).
   - **Ciclo**: o selo do anual diz "economize X%".
6. **Preços no celular**: carrossel com snap, com cartões de 80% da largura (o próximo aparece cortado),
   botões de 44 px e "Plano X de 6". Só a lista rola de lado. No wizard, o carrossel abre no plano
   selecionado.
7. **Centavos**: recomendo "R$ 159,20" no lugar de "R$ 159,2" (o `formatMoney` atual corta o zero). Ver
   `pricing/spec.md` §6.
8. **Cadastro em 2 etapas.**
   - **Indicador**: ocupa o lugar do selo do `AuthHeading`, com texto "Etapa n de 2: …" e uma barra de 2
     segmentos.
   - **Plano escolhido**: o selo avisa "Você contrata depois de criar o agente".
   - **Código**: 6 caixas `h-14` em `font-ui-mono`; aceitam colar e `one-time-code`; enviam ao completar.
   - **Com `requiresNewCode`**: as caixas são desabilitadas e o reenvio vira o botão principal.
9. **Wizard em foco.**
   - **Moldura**: sem o menu lateral. O topo tem o logo, as etapas e "Sair" (que faz logout: sem agente,
     qualquer outra saída cairia de novo no wizard).
   - **Barra de ação**: fixa no rodapé, com o resumo do plano.
   - **Pagamento pulado**: a etapa 3 fica tracejada com "Grátis: sem pagamento".
10. **Pagamento dentro do wizard.** O `CheckoutPage` com `origem=primeiro-agente` troca só o cabeçalho:
    entram o topo do wizard e um título compacto, e o stepper de 4 passos do checkout continua. Os botões
    finais viram "Ir para o painel".

### Pontos para o `frontend-react-developer`

- **`/admin/comecar` com agente.** O R5 diz que uma conta com agentes que abre `/admin/comecar` volta a
  `/admin`. Mas, na etapa 2, o agente já existe. A spec do wizard propõe guardar o `agentId` recém-criado
  em `sessionStorage` (`avabot.firstAgentId`) para o wizard reconhecer o próprio fluxo. Confirme com o
  `analyst` se isso deve entrar no contrato.
- **Imagem no Gratuito.** O Gratuito não inclui "Nome e imagem". A imagem escolhida na etapa 1 é gravada,
  mas só aparece a partir do Basic. A tela avisa isso, seguindo a regra atual do `AgentImageField`.

## Medição (SC-001)

**Método**: altura total do documento (`document.documentElement.scrollHeight`) a 1366×768 e a 390×844.

**Atual (estimativa)**: soma das alturas das seções a partir das classes de padding, `min-height`,
alturas fixas (`h-[420px]` dos demos), tamanho das fontes e da imagem 1024×1024 do retrato. **É uma
estimativa.**

**Atual (conferência)**: em 2026-12-09, a página atual (`npx vite`, sem mudar código) foi medida no Chrome
headless com um iframe de 1366×768 e de 390×844. A estimativa ficou a 1% (desktop) e a 7% (celular) da
medida. O T014 deve repetir a medição no navegador.

### Página atual, por seção (px)

| Seção | 1366 · estimativa | 1366 · medido | 390 · estimativa | 390 · medido |
|-------|------------------:|--------------:|-----------------:|-------------:|
| Topo | 69 | 71 | 69 | 71 |
| Abertura (`pb-28 pt-24`, retrato 460 px) | 691 | 704 | 1090 | 1059 |
| WhatsApp (`py-32`, demo 580 px) | 837 | 837 | 1370 | 1303 |
| Telegram (`py-32`, demo 580 px) | 837 | 838 | 1354 | 1293 |
| Recursos (`py-32`, 6 cartões `auto-rows-fr`) | 1051 | 1058 | 2366 | 2079 |
| Personalização (`py-32`, 3 cartões + prévia) | 997 | 1002 | 1411 | 1386 |
| Rodapé | 105 | 109 | 145 | 129 |
| **Total** | **4587** (≈ 6,0 telas) | **4619** | **7805** (≈ 9,2 telas) | **7320** |

### Meta e previsão

| Viewport | Atual (estimativa) | Meta (≤ 50%) | Novo layout (previsto) | % da atual |
|----------|-------------------:|-------------:|-----------------------:|-----------:|
| 1366×768 | 4587 px (medido: 4619) | **≤ 2293 px** | **2189 px** (≈ 2,9 telas) | 47,7% (47,4% do medido) |
| 390×844 | 7805 px (medido: 7320) | **≤ 3660 px** ¹ | **3165 px** (≈ 3,8 telas) | 40,6% (43,2% do medido) |

¹ **Meta do celular**: usa a medida (3660), que é mais rigorosa que 50% da estimativa (3902).

**Previsão do novo layout**: medida no mockup `landing/index.html` (o mesmo método), com a nova seção de
preços incluída.

### Novo layout, por seção (px)

| Seção | 1366 | 390 |
|-------|-----:|----:|
| Topo | 65 | 65 |
| Abertura | 372 | 503 |
| Canais | 377 | 615 |
| Recursos | 311 | 545 |
| Personalização | 311 | 517 |
| Preços (nova) | 564 | 622 |
| CTA + rodapé | 189 | 298 |
| **Total** | **2189** | **3165** |

**Folga**: no desktop são ~100 px abaixo da meta. Se a implementação crescer, os primeiros lugares a
cortar são:
1. o lead dos recursos;
2. o `md:py-10` → `md:py-8`;
3. o retrato da abertura (300 → 260 px).

## Medição da implementação (T014)

Medida em 2026-12-09 no build de produção do frontend, com Chrome headless e o catálogo real de planos
(cópia de `GET /plans` da homologação). Valor de `document.documentElement.scrollHeight` 4 s após o `load`.

| Viewport | Atual (medido) | Implementado | % da atual | Meta (≤ 50%) |
|---|---:|---:|---:|---|
| 1366×768 | 4619 px | **2183 px** | 47% | ✅ |
| 390×844 | 7320 px | **3042 px** | 42% | ✅ |
