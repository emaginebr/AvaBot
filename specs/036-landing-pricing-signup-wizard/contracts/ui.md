# UI Contract: feature 036

O visual final vem do `ux-designer` em `design/`. Este contrato fixa as rotas, os estados e os textos.

## Página principal (`/`)

**Ordem das seções**:
1. Abertura (1 tela)
2. Canais (abas WhatsApp | Telegram)
3. Recursos (grade compacta)
4. Personalização (bloco lado a lado)
5. **Preços** (`id="precos"`)
6. CTA final e rodapé

**Topo**: Recursos · Preços · Entrar · **Criar conta**. "Preços" rola até `#precos`.

**Seção Preços**:
- **Dados**: lê `GET /plans` e mostra os planos ativos na ordem do catálogo.
- **Alternância**: "Mensal | Anual (economize X%)", com o percentual vindo do catálogo.
- **Cartão**:
  - nome e preço do ciclo (no anual, o equivalente mensal e o total anual);
  - tokens incluídos e lista de recursos;
  - no Max, o item "Personalizado" com a dica;
  - destaque do plano recomendado, como no painel.
- **Ação**: "Começar com {Plano}" ("Começar grátis" no Gratuito). Grava `avabot.signupPlan` e navega:
  - visitante: `/register?plano={key}&ciclo={cycle}`;
  - logado sem agente: `/admin/comecar`;
  - logado com agente: `/admin/plan`.
- **Carregamento**: esqueleto de 4 cartões.
- **Erro**: "Não foi possível carregar os planos." com "Tentar de novo".
- **Celular**: cartões em carrossel horizontal com snap, sem rolagem horizontal da página.

**Meta**: altura total ≤ 50% da atual a 1366×768 e a 390×844.

## Cadastro (`/register`) e confirmação (`/confirmar-email`)

**Indicador**: "Etapa 1 de 2: Sua conta" e "Etapa 2 de 2: Confirme seu e-mail".

**`/register`**:
- **Formulário**: o atual (nome, e-mail e senha).
- **Selo**: com `?plano`, mostra "Plano escolhido: {Plano}".
- **Sucesso**: grava a sessão e vai a `/confirmar-email`, preservando `redirect`.
- **E-mail já cadastrado**: "Este e-mail já tem conta." com o link "Entrar".

**`/confirmar-email`**:
- **Acesso**: rota protegida que aceita conta pendente. Se a conta já está confirmada, vai ao `redirect`
  ou a `/admin`.
- **Texto**: "Enviamos um código de 6 dígitos para **{email}**." e "Trocar e-mail".
- **Campo do código**:
  - 6 caixas, aceitando colar e só números;
  - `autocomplete="one-time-code"`;
  - envia sozinho ao completar.
- **Código errado**: "Código inválido ou vencido.", com "Você ainda tem {n} tentativas." Com
  `requiresNewCode`, mostra "Peça um novo código.".
- **Reenvio**: "Reenviar código" com contagem regressiva até `resendAvailableAt` ("Reenviar em 0:42").
  No 429, mostra a mensagem do servidor.
- **Trocar e-mail**: formulário inline (campo e "Enviar código"). No 409, "Este e-mail já tem conta.".
- **Sucesso**: o aviso "E-mail confirmado!" e a navegação para o `redirect` (convite) ou `/admin`. Sem
  agente, o `/admin` leva ao wizard.
- **Rodapé**: "Sair".

**`ProtectedRoute`**: com `user.emailVerified === false`, qualquer rota `/admin*` redireciona a
`/confirmar-email?redirect=…`. Um 403 com `codigo: "email_not_verified"` em qualquer chamada faz o mesmo.

## Wizard "Crie seu agente" (`/admin/comecar`)

**Layout**: em foco, sem menu lateral, com o logo, o indicador de etapas e "Sair".

**Etapas**: 1 Dados básicos · 2 Selecionar plano · 3 Pagamento. A etapa 3 aparece com o rótulo "Grátis:
sem pagamento" quando o Gratuito está selecionado.

**1. Dados básicos**:
- **Campos**:
  - "Nome do agente" (obrigatório, os limites do cadastro atual);
  - "Descrição" (opcional, curta);
  - imagem opcional, com as imagens prontas (feature 030).
- **"Continuar"**: cria o agente (`POST /agents`) e o seleciona como ativo.
- **Agente já criado**: ao voltar, o nome e a descrição ficam só para leitura, com "Editar depois no
  painel".

**2. Selecionar plano**:
- **Cartões**: os mesmos da página principal (`PlanCards`), com a alternância mensal/anual.
- **Plano pré-selecionado**: vem de `avabot.signupPlan`; o Gratuito é o padrão.
- **Gratuito**:
  - o botão é "Concluir";
  - limpa o `avabot.signupPlan`;
  - vai a `/admin` com o aviso "Agente {nome} criado!".
- **Pago**:
  - o botão é "Ir para o pagamento";
  - navega a `checkoutUrl({ tipo: 'assinatura', agente, plano, ciclo, origem: 'primeiro-agente' })`.

**3. Pagamento** (`CheckoutPage` com a origem `primeiro-agente`):
- **Cabeçalho**: o do wizard, com "Pagamento" ativa. O resto da tela é o checkout atual.
- **Voltar**: no 1º passo do checkout, volta a `/admin/comecar?etapa=plano`.
- **Cartão aprovado**: limpa o `avabot.signupPlan` e vai a `/admin` com "Tudo pronto! Seu plano {Plano}
  está ativo.".
- **PIX ou boleto gerado**:
  - mostra o QR Code ou a linha digitável;
  - o botão "Ir para o painel" limpa o plano lembrado;
  - o painel mostra "Aguardando pagamento".

**Saída no meio**: se o agente já existe, o painel normal abre, porque o redirecionamento só acontece
sem agente. A página "Plano" permite contratar depois.

## Painel (`AdminLayout`)

Depois de `loadAgents()`, uma lista vazia redireciona a `/admin/comecar`. A exceção é
`/admin/account`.
