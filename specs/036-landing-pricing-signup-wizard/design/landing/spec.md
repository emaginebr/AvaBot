# Página principal reduzida: especificação

Mockup: [`index.html`](index.html). Ele abre direto no navegador e mostra o `scrollHeight` no canto
inferior esquerdo. `?precos=loading` e `?precos=error` mostram os estados da seção de preços.
Rotas e textos: [`contracts/ui.md`](../../contracts/ui.md). Medição: [`../README.md`](../README.md).

- **Direção**: a identidade atual da página, em versão **editorial compacta**:
  - títulos em `font-display` (Instrument Serif) com a palavra de destaque em `text-ava-600`;
  - texto em `font-body` (DM Sans);
  - o fundo branco com bolhas `ava-100/200` desfocadas e a grade de pontos na abertura;
  - cartões `rounded-xl/2xl` com borda `gray-200`.

  Nenhuma cor, fonte ou sombra nova. As cores do WhatsApp e do Telegram, que já existem nos demos, viram
  tokens opcionais (ver [`../tokens.css`](../tokens.css)).
- **O que deixa a página mais curta**:
  1. as seções saem de `py-24/32` para `py-8 md:py-10`;
  2. os 2 demos viram 1 quadro com abas;
  3. os selos de seção saem; fica só o da abertura;
  4. recursos e personalização ficam lado a lado e compactos;
  5. o CTA final e o rodapé viram um bloco só.

## 1. Estrutura e alturas previstas

Medidas do mockup no Chrome (`document.documentElement.scrollHeight`, 2026-12-09):

| # | Seção (`id`) | Componente | 1366×768 | 390×844 |
|---|--------------|------------|---------:|--------:|
| 0 | Topo | `LandingNav` | 65 | 65 |
| 1 | Abertura | `LandingHero` | 372 | 503 |
| 2 | `#canais` | `ChannelsSection` | 377 | 615 |
| 3 | `#recursos` | `FeaturesSection` (refeita) | 311 | 545 |
| 4 | `#personalizacao` | `AgentCustomization` (refeita) | 311 | 517 |
| 5 | `#precos` | `PricingSection` → `PlanCards` | 564 | 622 |
| 6 | CTA + rodapé | `LandingFooter` | 189 | 298 |
| | **Total** | | **2189** | **3165** |

- **`max-w-6xl`**: o container de todas as seções, com `px-5 md:px-6`.
- **`scroll-mt-16`**: nas seções com âncora, para compensar o topo fixo.

## 2. Topo (`LandingNav`)

- `sticky top-0 h-16 border-b border-gray-100 bg-white/85 backdrop-blur-lg`.
- **Itens**: logo (o atual), "Recursos" (`#recursos`, só a partir de `md`), "Preços" (`#precos`),
  "Entrar" (link; com borda a partir de `md`) e "Criar conta" (primário `bg-ava-600`). Tudo com
  `min-h-11` e `whitespace-nowrap`.
- **Celular**: "Recursos" some, porque não cabe ao lado dos outros três e a seção fica a uma rolagem da
  abertura. O nome "AvaBot" vira `sr-only` abaixo de 360 px.
- **Rolagem**: `html { scroll-behavior: smooth }`, desligado com `prefers-reduced-motion`.
- **A11y**: o link "Pular para o conteúdo" vem antes do topo.

## 3. Abertura (`LandingHero`), uma tela só

A abertura mais o topo ocupam 437 px no notebook (de 768) e 568 px no celular (de 844). A seção de
canais aparece abaixo da dobra e indica que há mais conteúdo.

**Grade**: `md:grid-cols-[1.15fr_1fr]`, `py-8`.

**Texto**:
- **Selo**: "Plataforma de agentes inteligentes", o atual.
- **`h1`**: "Converse com seus **clientes** usando IA" (`text-[42px] md:text-[52px] lg:text-[56px]
  leading-[1.04]`), com o traço sob "clientes" como hoje.
- **Lead**: mais curto, "Agentes de IA que entendem o seu negócio e atendem em tempo real no site, no
  WhatsApp e no Telegram." (2 linhas no desktop).
- **CTAs**: "Criar conta grátis" (primário → `/register`) e "Ver preços" (secundário → `#precos`). No
  celular, os dois ficam lado a lado (`grid-cols-[1.35fr_1fr]`).
  - O antigo "Comece agora" apontava para `#como-funciona`, que não existe; ele sai.
- **Garantias**: "Comece no Gratuito" e "Sem cartão para começar", com check `text-ok`. No `lg`, ficam
  ao lado dos botões.

**Imagem**:
- **Desktop**: o retrato `ava-inicial.png` reduzido a 300 px (era 460), com os mesmos cartões
  flutuantes ("Online agora", "Ava respondeu", "+2.4k").
- **Celular**: sem o retrato (era o que mais alongava a abertura). Fica só o cartão "Ava respondeu" com o
  avatar `ava-foto.png`, como um cartão comum abaixo dos botões.

## 4. Canais (`ChannelsSection`, novo, usa os demos atuais)

- **Grade**: `md:grid-cols-[1fr_340px]`. À esquerda: `h2` "A Ava atende onde seu cliente **já está**",
  o lead (só a partir de `md`), as abas e a lista. À direita: o quadro do demo.
- **Abas** (padrão APG, ativação automática):
  - `role="tablist"` com "WhatsApp" e "Telegram";
  - aba ativa: `bg-wa-900 text-white` (7,7:1) / `bg-ava-700 text-white` (8,2:1; o azul do Telegram `#1b92d1` dá só 3,4:1 com branco); as duas têm o ponto da cor do canal, e
    o nome escrito garante que a cor não é a única pista;
  - teclado: ← → trocam de aba, e só a aba ativa tem `tabIndex=0`.
- **Painel** (`role="tabpanel"`): a lista do canal, resumida dos demos atuais.
  - **WhatsApp**: "WhatsApp API e grupos", "Respostas instantâneas e naturais", "Passa para um humano
    quando faz sentido", "Controle de quem pode usar a IA".
  - **Telegram**: "Configuração em 2 minutos com o BotFather", "Histórico junto com o chat do site",
    "Coleta leads sem formulário".
  - 2 colunas a partir de `sm`.
- **Quadro do demo**: o `WhatsappDemo`/`TelegramDemo` atual ganha a prop `variant="compact"`, que:
  - tira a seção, o texto e a lista do componente (renderiza só o "celular");
  - troca a moldura por `rounded-[1.75rem] border-[6px]`, sem o notch;
  - deixa o cabeçalho em `h-[52px]`, a área do chat em `h-[184px]` e a barra de digitação em `h-12`.
    Total: 296 px (era 580).
- **Demo é decorativo**: o quadro é `aria-hidden="true"`, porque a lista já descreve o canal.
- **Roteiro animado**: continua; começa quando o quadro entra na tela (o `IntersectionObserver` atual) e
  recomeça ao trocar de aba. Com `prefers-reduced-motion`, mostra o roteiro inteiro parado.

## 5. Recursos (`FeaturesSection`, refeita)

- **Cabeçalho**: em linha a partir de `lg`. O `h2` "Tudo para **automatizar** o atendimento" à esquerda e
  o lead à direita (o lead só a partir de `md`).
- **Grade**: `grid-cols-2 lg:grid-cols-3`, `gap-2 md:gap-2.5`, com 6 `FeatureTile`.
- **`FeatureTile`**: `rounded-xl border p-3`.
  - celular: ícone em cima, título e frase embaixo;
  - a partir de `md`: ícone à esquerda (`md:flex-row`).
  - ícone `h-8 w-8 md:h-9 md:w-9` em `from-ava-50 to-ava-100`;
  - os 2 de destaque ("Site, WhatsApp e Telegram" e "Sistemas da empresa") ganham borda `ava-200`,
    fundo `ava-50/40` e ícone sólido `bg-ava-600`, no lugar do selo "Destaque" e das fileiras de chips.
- **Textos** (uma frase curta cada, que cabe em 1 linha no desktop):

| Título | Frase |
|--------|-------|
| Agentes inteligentes | Prompt, personalidade e o contexto do seu negócio. |
| Base de conhecimento | PDFs, manuais e FAQs viram respostas precisas. |
| Site, WhatsApp e Telegram | Widget pronto para o site e os mensageiros. |
| Sistemas da empresa | CRM, ERP, planilhas e APIs em tempo real. |
| Chat em tempo real | Respostas em streaming, sem tela congelada. |
| Coleta de leads | Nome, e-mail e telefone dentro da conversa. |

## 6. Personalização (`AgentCustomization`, refeita)

- **Grade**: `md:grid-cols-2`.
- **Esquerda**: o `h2` "Cada negócio tem uma **voz**. O seu agente também.", o lead (só a partir de `md`)
  e o seletor.
- **Seletor**: `role="radiogroup"` com 3 botões `role="radio"` lado a lado (`grid-cols-3`, `min-h-14`).
  - cada botão tem o avatar de 36 px, o nome em `font-display` e a função (a função some no celular,
    onde o avatar fica em cima do nome);
  - o selecionado ganha o contorno de 2 px na cor do agente (o mesmo efeito de hoje);
  - as setas movem a seleção.
- **Direita**: a prévia compacta, num cartão `rounded-3xl`:
  - o cabeçalho colorido (`py-3.5`, avatar de 40 px, nome e função);
  - 2 campos lado a lado: "Tom de voz" e "Cor da marca" (saem "Nome" e "Função", que já estão no
    cabeçalho);
  - a 1ª mensagem.
- **Leitor de tela**: a prévia tem `aria-live="polite"` e anuncia o agente escolhido.

## 7. Preços (`PricingSection`, `id="precos"`)

- **Cabeçalho**: `flex flex-wrap items-end justify-between`, com:
  - à esquerda, o `h2` "Comece grátis. Cresça quando quiser." (o `id` vai para o `aria-labelledby` da
    seção);
  - à direita, o `CycleToggle` com "economize X%".
- **Cartões**: `PlanCards mode="start" layout="carousel"` (ver [`../pricing/spec.md`](../pricing/spec.md)).
  O desktop mostra 6 colunas; o celular, o carrossel com snap.
- **Celular**: abaixo do carrossel, o texto vivo "Plano X de 6 · arraste para ver os outros" e os botões
  de 44 px "Plano anterior" / "Próximo plano".
- **Ações**: o clique em "Começar com {Plano}" grava o `avabot.signupPlan` e navega (contrato).
- **Estados**: esqueleto de 4 cartões; erro com "Tentar de novo".
- **Sem nota de rodapé**: o "a cada 30 dias" já está em cada cartão.

## 8. CTA final e rodapé (`LandingFooter`)

- **Bloco**: um `footer` com o mesmo degradê do `AuthLayout` (`from-ava-950 via-[#161f66] to-ava-900`) e
  uma bolha `ava-600/45` desfocada.
- **Linha 1**:
  - à esquerda, o `h2` "Seu agente no ar ainda hoje" + "Crie a conta, confirme o e-mail e monte o
    primeiro agente em minutos.";
  - à direita, "Criar conta grátis" (branco, texto `ava-800`) e "Entrar" (contorno `white/25`).
- **Linha 2** (após `border-t border-white/12`): o logo, "© {ano}. Todos os direitos reservados." e
  "Desenvolvido por Emagine" (link `text-ava-200`).
- **Contraste**: `white/70` sobre `ava-950` dá cerca de 9,4:1, e `ava-200` sobre `ava-950`, 10,6:1.

## 9. Mantido

- O `ChatWidget` (bolha fixa da Ava) não muda e não entra na altura.
- As imagens `ava-inicial.png`, `ava-foto.png` e `biia-foto.png` continuam as mesmas.
- As metas do `index.html` (título, descrição, palavras-chave) continuam. Não há conteúdo novo que
  peça mudança.

## 10. Acessibilidade (checklist)

- [ ] Contraste ≥ 4,5:1 em todo texto. O texto secundário em `gray-500` sobre branco dá 4,8:1; o
      `ink-3`, 5,7:1.
- [ ] Alvos de toque ≥ 44 px: topo, CTAs, abas (`pointer-coarse:min-h-11`), seletor de agente, botões
      do carrossel e botões dos cartões.
- [ ] Anel de foco visível (`outline-ava-600`) em todos os interativos.
- [ ] `prefers-reduced-motion`: sem `animate-ping`, sem rolagem suave, sem roteiro animado e sem
      esqueleto pulsando.
- [ ] Nenhuma informação só por cor: recursos incluídos com check ou "—" e texto `sr-only`; abas com o
      nome do canal.
- [ ] Sem rolagem horizontal da página a 390 px (só a lista de preços rola de lado).
