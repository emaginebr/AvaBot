# Cadastro em 2 etapas e "Confirme seu e-mail": especificação

Mockup: [`index.html`](index.html) (estados A a H). Textos e rotas:
[`contracts/ui.md`](../../contracts/ui.md); respostas da API: [`contracts/api.md`](../../contracts/api.md).

- **Moldura**: o `AuthLayout` atual (fundo `ava-950`, logo, cartão branco de 440 px, "Voltar ao site").
  Nada muda no layout.
- **Fontes e cores**: as das telas de autenticação (`font-brand` nos títulos, `font-ui` no texto,
  `font-ui-mono` nos dígitos). Nada novo.

## 1. Componentes

### `SignupStepIndicator` (novo, `components/auth/`)

Ocupa o lugar do selo do `AuthHeading` (prop `badge` some nessas duas telas).

| Prop | Tipo | Uso |
|------|------|-----|
| `step` | `1 \| 2` | etapa atual |
| `label` | `string` | "Sua conta" / "Confirme seu e-mail" / "concluída" |
| `done` | `boolean` | etapa 2 concluída (tudo verde) |

- **Texto**: "Etapa {n} de 2: {label}" (`text-[12.5px] font-medium`, "Etapa n de 2" em `text-ava-700`).
- **Barra**: 2 segmentos `h-1.5 rounded-full`: concluído `bg-ok`, atual `bg-ava-600`, futuro
  `bg-gray-200`. A barra é `aria-hidden`; o texto basta.
- A cor nunca é a única pista: o texto diz a etapa.

### `ChosenPlanBadge` (novo, `components/auth/`)

Só em `/register` com `?plano` válido no catálogo (`GET /plans`). Com um plano inválido, não aparece.

- **Visual**: faixa `rounded-xl border-ava-200 bg-ava-50` com ícone `spark` em quadrado `bg-ava-600`.
- **Texto**: "Plano escolhido: **{Plano}** · {mensal|anual}" e, abaixo, "Você contrata depois de criar o
  agente." (`text-ink-3`). Esse aviso evita que a pessoa ache que será cobrada no cadastro.
- **"Trocar"**: link para `/#precos`. O `avabot.signupPlan` continua gravado até outra escolha.

### `CodeInput` (novo, `components/auth/`)

| Prop | Tipo |
|------|------|
| `value` | `string` (0 a 6 dígitos) |
| `onChange` | `(value: string) => void` |
| `onComplete` | `(code: string) => void`, chamado quando chega a 6 dígitos |
| `status` | `'idle' \| 'error' \| 'success' \| 'disabled'` |
| `describedBy` | `string` (id do erro ou da dica) |

**Visual**:
- `grid grid-cols-6 gap-2`;
- cada caixa `h-14 rounded-xl text-center font-ui-mono text-2xl`, com largura de 1/6 (47 px no celular e
  ~57 px no desktop; toque ≥ 44 px).

| Estado da caixa | Classes |
|-----------------|---------|
| vazia | `border-gray-300 bg-white` |
| em foco | `border-ava-600 ring-4 ring-ava-100` |
| preenchida | `border-ava-300 bg-ava-50/50` |
| erro | `border-err bg-err-bg/40` (todas) |
| sucesso | `border-ok bg-ok-bg text-ok` (todas) |
| desabilitada | `bg-gray-50 border-gray-200 opacity-60` |

**Comportamento**:
- **Entrada**: só dígitos (`inputMode="numeric"`, `pattern="[0-9]*"`). Um caractere que não é dígito é
  ignorado.
- **Foco**: digitar avança para a próxima caixa. Backspace numa caixa vazia volta e apaga a anterior.
  As setas ← → movem o foco.
- **Colar**: em qualquer caixa, distribui até 6 dígitos a partir da 1ª e chama `onComplete` se completar.
  Caracteres que não são dígitos ("123 456", "123-456") são descartados.
- **`autocomplete="one-time-code"`** na 1ª caixa: no iOS e no Android, o código do e-mail aparece no
  teclado e preenche as 6 caixas pelo mesmo caminho do "colar".
- **Envio**: ao completar, envia sozinho; não há botão "Confirmar". Durante o envio, `status='disabled'`.
- **Erro**: as caixas ficam vermelhas, o código fica selecionado e o foco volta à 1ª caixa. Digitar de
  novo substitui o código inteiro.

**A11y**:
- `fieldset` com `legend` "Código de confirmação" e cada caixa com `aria-label="Dígito n de 6"`;
- `aria-invalid` no grupo em erro, e `aria-describedby` apontando para o alerta.

### `ResendCodeButton` (novo)

- **Contagem**: até `resendAvailableAt`, o botão fica desabilitado com "Reenviar em 0:42" (`font-ui-mono
  tabular-nums`). Depois, vira "Reenviar código" (`text-ava-700 font-semibold`).
- **Atualização**: o texto muda a cada segundo, mas **não** vai para uma região viva. Quando o reenvio
  libera, uma região `aria-live="polite"` diz "Você já pode reenviar o código.".
- **Ao clicar**: `POST resend`.
  - **200**: aviso "Enviamos um novo código." e a contagem recomeça pelo `resendAvailableAt` novo.
  - **429**: a mensagem do servidor num alerta `warn` (estado G), e a contagem segue o
    `dados.resendAvailableAt`.
- **Rótulo**: `min-h-11`, junto com a dica "Não chegou? Veja o spam." num bloco `rounded-xl bg-gray-50`.

### `ChangeEmailInline` (novo)

- **Botão "Trocar e-mail"**: `aria-expanded`/`aria-controls`, abaixo do texto com o e-mail.
- **Aberto**: um formulário em `rounded-2xl border-ava-200 bg-ava-50/60 p-4`, com:
  - o campo "Novo e-mail" (`type=email`, `autocomplete=email`), já preenchido e com o foco;
  - "Enviar código" (primário) e "Cancelar" (secundário).
- **Escondido enquanto aberto**: o `CodeInput` e o reenvio, porque o código antigo vai ser trocado.
- **Respostas**:
  - **200**: atualiza o e-mail na tela e no store, fecha o formulário, limpa as caixas e mostra o aviso
    "Enviamos um código para {email}.";
  - **409**: "Este e-mail já tem conta." no campo (`aria-invalid`);
  - **400**: a validação do campo;
  - **429**: igual ao reenvio.
- **"Cancelar"**: fecha e devolve o foco ao botão "Trocar e-mail".

## 2. Telas

### `/register` (estados A e B)

- **Cabeçalho**: `SignupStepIndicator step=1 label="Sua conta"`.
- **Título**: "Crie sua **conta**". O lead passa a ser "Depois, confirme o e-mail com um código."
- **Plano**: `ChosenPlanBadge` quando houver `?plano`.
- **Formulário**: o atual. O botão passa a "Criar conta e receber o código".
- **E-mail já cadastrado (409)**: `FormAlert` "Este e-mail já tem conta." com o link "Entrar", que leva a
  `/login?email={email}&redirect=…`. O campo de e-mail fica com borda `err`.
- **Sucesso**: vai a `/confirmar-email`, preservando o `redirect`. O toast "Conta criada com sucesso"
  sai; o aviso agora é o texto da tela seguinte.

### `/confirmar-email` (estados C a H)

**Ordem dos elementos no cartão**:
1. indicador;
2. ícone `mail` (48 px, `bg-ava-50`);
3. o título "Confirme seu **e-mail**";
4. o texto "Enviamos um código de 6 dígitos para **{email}**.";
5. "Trocar e-mail";
6. o `CodeInput` com a dica "O código vale por 15 minutos.";
7. o bloco de reenvio;
8. a divisória e "Sair".

**Erros** (`FormAlert tone="error"`, com o "tremor" `animate-auth-shake`, que some com
`prefers-reduced-motion`):

| Resposta | Texto |
|----------|-------|
| 400, `attemptsLeft > 0` | "Código inválido ou vencido." + "Você ainda tem {n} tentativas." (1: "Você ainda tem 1 tentativa.") |
| 400, `requiresNewCode` | "Código inválido ou vencido." + "Peça um novo código." As caixas ficam desabilitadas e o botão principal vira "Enviar um novo código" (estado E), assim que o reenvio estiver liberado; antes disso, mostra a contagem. |
| 400, formato | não acontece pela UI (só dígitos); se vier, mostra a mensagem do servidor |
| rede | "Erro ao conectar com o servidor." |

**Sucesso** (estado H): as caixas ficam verdes, o título vira "E-mail confirmado!" (recebe o foco) e
"Abrindo o painel…". Depois de ~800 ms (0 ms com `prefers-reduced-motion`), vai ao `redirect` ou a
`/admin`, com o toast "E-mail confirmado!". No `/admin`, uma conta sem agente cai no wizard.

**"Sair"**: botão terciário com o ícone `logout`. Faz logout e vai a `/login`.

**Recarregar a tela**: `GET auth/email-verification` restaura o e-mail e a contagem.

## 3. Celular (390 px)

- **Cartão**: `px-5` (o `AuthLayout` já faz isso abaixo de 620 px).
- **Caixas**: 6 de ~47 px com `gap-2`, cabendo em 326 px.
- **E-mail longo**: quebra com `break-all`, para não estourar o cartão.
- **Teclado**: abre numérico, e a sugestão de "código do e-mail" do sistema aparece no teclado.
