# Research: Preços na página principal, cadastro com confirmação de e-mail e wizard do primeiro agente

## R1. Situação do e-mail na conta

- **Decision**: coluna `email_verified_at timestamptz null` em `avabot_users`. A conta está confirmada
  quando a coluna não é nula. A migração preenche `email_verified_at = created_at` em todas as contas que
  já existem (FR-008).
- **Rationale**: a data serve de auditoria e responde "confirmado ou não" sem um campo booleano à parte.
- **Alternatives considered**:
  - `status = 2` (pendente) no `Status` atual: mistura conta inativa com e-mail pendente e quebraria
    `IsActive`;
  - booleano: perde a data.

## R2. Código de confirmação

- **Decision**:
  - **Tabela**: `avabot_email_verification_codes`, com um registro por envio.
  - **Geração**: 6 dígitos com `RandomNumberGenerator.GetInt32(0, 1_000_000)`, formatados com zeros à
    esquerda.
  - **Armazenamento**: só o `code_hash` = SHA-256 de `"{userId}:{code}"` (hex).
  - **Validade**: 15 minutos.
  - **Código vigente**: um só, o último não usado. Um envio novo invalida os anteriores
    (`invalidated_at`).
  - **Tentativas**: cada erro soma `attempts` no código vigente. Na 5ª, o código é invalidado e a
    mensagem pede um novo.
  - **Reenvio**: exige 60 s desde o último envio e no máximo 5 envios por hora por usuário, contados na
    própria tabela.
  - **Comparação**: em tempo constante (`CryptographicOperations.FixedTimeEquals`).
- **Rationale**:
  - com 6 dígitos, 5 tentativas e 15 minutos, a chance de acertar no chute é de 1 em 200 mil por código;
  - os limites de envio contêm abuso do provedor de e-mail;
  - o resumo com o `userId` impede reaproveitar o mesmo hash entre contas.
- **Alternatives considered**:
  - link com token: tira o visitante do fluxo, e a spec pediu código;
  - código em claro: viola a regra de secrets.

## R3. Bloqueio do painel para conta pendente

- **Decision**: a policy padrão do `[Authorize]` ganha o `EmailVerifiedRequirement`:
  - **Handler**: lê `User.GetUserId()` e consulta `email_verified_at` pelo repositório.
  - **Cache**: o resultado positivo fica 60 s no `IMemoryCache`; o negativo não é guardado, para a
    liberação valer logo depois da confirmação.
  - **Recusa**: devolve **403** com `{ sucesso: false, mensagem: "Confirme seu e-mail para continuar.",
    codigo: "email_not_verified" }`, por um `IAuthorizationMiddlewareResultHandler`.
  - **Policy `PendingEmail`** (só JWT autenticado): vale para `GET auth/me`, `PUT auth/me` (nome) e os 3
    endpoints de confirmação.
  - **Sair**: é só no cliente; não precisa de endpoint.
  - **Login**: continua anônimo e emite o mesmo JWT. O `user.emailVerified` da resposta diz ao frontend
    para onde ir.
  - **Policy do MCP**: não muda. O token do agente nunca pertence a uma conta pendente, porque a conta
    pendente não tem agente.
  - **WebSocket do painel**: exige membro do agente, e a conta pendente não é membro de nenhum. Não muda.
- **Rationale**:
  - mantém as claims da constitution (`sub`, `email`, `name`);
  - a liberação vale na hora, sem trocar o token;
  - um token antigo de conta pendente nunca passa.
- **Alternatives considered**:
  - claim `email_verified` no JWT: exige trocar o token na confirmação, e um token velho com `false` só
    vence em 30 dias; além disso, muda a tabela de claims da constitution;
  - filtro por controller: fácil de esquecer num controller novo.

## R4. E-mail de boas-vindas

- **Decision**:
  - o cadastro deixa de enfileirar o e-mail de boas-vindas;
  - a confirmação enfileira o boas-vindas uma única vez, na transição de pendente para confirmado;
  - o código vai pelo modelo novo `email-verification`, no layout da feature 025, com o código em
    destaque e a validade de 15 minutos;
  - o envio do código é **síncrono com a fila**: a falha ao enfileirar devolve erro e o reenvio fica
    disponível.
- **Rationale**: as boas-vindas ficam só para e-mails reais, e o código precisa chegar.
- **Alternatives considered**: mandar os dois e-mails no cadastro, o que gera ruído para e-mails
  digitados errado.

## R5. Quando abrir o wizard "Crie seu agente"

- **Decision**:
  - o `AdminLayout`, depois de carregar a lista de agentes (`GET /agents`, que já devolve os agentes de
    que o usuário é membro), redireciona para `/admin/comecar` quando a lista vem vazia e a rota atual
    não é `/admin/account`;
  - a página `/admin/comecar` fica fora do `AdminLayout`, com um layout próprio: logo, etapas e "Sair";
  - uma conta com agentes que abre `/admin/comecar` volta para `/admin`.
- **Rationale**:
  - a lista já é carregada no layout, então não há chamada nova;
  - "membro conta como vínculo" é exatamente o que o `GET /agents` devolve.
- **Alternatives considered**: um campo `hasAgents` no `/auth/me`, o que seria duplicado.

## R6. Plano lembrado da página principal

- **Decision**:
  - **Gravação**: o `localStorage` guarda `avabot.signupPlan` = `{ planKey, billingCycle, savedAt }`.
  - **Leitura**: a etapa "Selecionar plano" pré-seleciona esse plano se ele estiver no catálogo ativo.
  - **Validade**: a chave é apagada ao concluir o wizard e expira em 7 dias.
  - **URL**: o cadastro recebe `?plano=pro&ciclo=monthly` só para o visual ("Você escolheu o Pro"). A
    fonte é o `localStorage`, porque a confirmação do e-mail pode acontecer em outra visita.
- **Rationale**: não precisa de backend. O plano é só uma preferência, e o preço vem sempre do catálogo.
- **Alternatives considered**: gravar na conta, o que exigiria uma coluna sem valor de negócio.

## R7. Pagamento dentro do wizard

- **Decision**: o wizard faz as etapas 1 e 2 na própria página:
  - a etapa 1 cria o agente pelo `POST /agents` no Gratuito, sem `planKey`;
  - na etapa 2, o Gratuito termina o wizard: limpa o plano lembrado, seleciona o agente e vai para
    `/admin` com o aviso "Agente criado";
  - num plano pago, a etapa 2 navega para `checkoutUrl({ tipo: 'assinatura', agente, plano, ciclo,
    origem: 'primeiro-agente' })`.

  O `CheckoutPage`, com a origem `primeiro-agente`:
  - troca o cabeçalho pelo das 3 etapas do wizard, com "Pagamento" ativa;
  - esconde o menu lateral, porque a rota fica dentro do layout com o modo foco;
  - leva "Voltar" para a etapa 2 do wizard;
  - na confirmação, ou ao sair com PIX ou boleto pendentes, vai para `/admin` com "Tudo pronto! Seu plano
    {plano} está ativo." ou "Aguardando pagamento".

  A origem `primeiro-agente` entra na lista fechada `CHECKOUT_ORIGINS`.
- **Rationale**:
  - reaproveita 100% do checkout (PIX, boleto, cartão, cartão salvo, prévia e regras das features 032 a
    035);
  - a única diferença é visual.
- **Alternatives considered**:
  - copiar os passos do checkout para dentro do wizard: duplica a lógica de pagamento;
  - criar o agente já com `planKey`: o fluxo atual faz isso, mas o wizard precisa da etapa de plano
    separada.

## R8. Página principal mais curta

- **Decision**: o `ux-designer` entrega `design/landing/` (HTML, CSS e especificação dos componentes).
  - **Abertura**: uma tela só, sem a ilustração alta.
  - **Canais**: WhatsApp e Telegram juntos em "Canais", com abas, usando os demos atuais num quadro
    menor.
  - **Recursos**: em grade de 6 cartões curtos.
  - **Personalização**: vira um bloco lado a lado.
  - **Preços**: novo, com a alternância mensal/anual e os cartões compartilhados com o wizard.
  - **Fechamento**: CTA curto e rodapé.

  A meta é medida pela altura total do documento (`document.documentElement.scrollHeight`) a 1366×768 e
  a 390×844, antes e depois. A nova deve ser ≤ 50% da atual.
- **Rationale**: é uma medida objetiva para o SC-001.
- **Alternatives considered**: tirar seções inteiras, o que perde conteúdo que a spec pediu para manter.

## R9. Cadastro por convite

- **Decision**: continua o `?redirect=/convite/{token}&email=…` atual.
  - A tela de confirmação preserva o `redirect`.
  - Depois de confirmar, o usuário vai ao `redirect` e aceita o convite.
  - Como o usuário passa a ser membro, o wizard não abre.
- **Rationale**: o fluxo de convite não muda; só ganha a etapa de confirmação no meio.
