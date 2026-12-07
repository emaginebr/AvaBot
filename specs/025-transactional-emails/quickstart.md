# Quickstart: validar os emails transacionais

## 1. Local, sem MailerSend (envio desligado)

```bash
cd backend
dotnet build
dotnet test AvaBot.Tests
```

O teste unitário cobre:
- `MailerSendAppServiceTest`, com um handler HTTP falso: 202, `x-message-id`, supressão, 401, 403,
  422, 429 e timeout;
- `EmailTemplateRendererTest`: todos os modelos, a codificação e um campo faltando;
- `EmailDispatcherTest`: fila, nova tentativa em erro transitório, nenhuma em 422, e o envio
  desligado;
- `UserServiceTest`: pedido neutro, limite de 3 por hora, link usado, vencido e cancelado,
  redefinição e liberação do bloqueio;
- `AgentInviteServiceTest`, `AgentServiceTest` e `AgentMemberServiceTest`: o email certo para cada
  destinatário, e a ação principal continua quando o email falha.

Frontend:

```bash
cd frontend
npm run lint
npm run build
```

Na API rodando sem token (`dotnet run --project AvaBot.API`), pedir a recuperação de uma conta que
existe gera no log `email não enviado: envio desligado (PasswordReset, userId=…)`. O link e o token
não aparecem no log.

## 2. Local, com um token de teste

```bash
export MailerSend__ApiToken="mlsn.…"   # token de teste, nunca no Git
cd backend && dotnet run --project AvaBot.API
```

1. No painel (`http://localhost:5173`), criar uma conta com um email real. Chega "Bem-vindo ao
   AvaBot", com assunto `[Dev] …`.
2. Fazer logout, clicar em **Esqueci minha senha** e informar o email. A tela mostra a mensagem
   neutra, e chega "Redefina sua senha do AvaBot".
3. Abrir o link. A barra de endereço fica `/redefinir-senha`, sem o token. Definir a senha nova.
   Isso leva ao login, e só a senha nova funciona. Chega "Sua senha do AvaBot foi alterada".
4. Abrir o mesmo link de novo. A tela mostra "Link inválido ou expirado".
5. Pedir a recuperação 4 vezes seguidas. Só chegam 3 emails.
6. Pedir com um email sem conta. A mesma mensagem aparece, e nenhum email sai.

## 3. Convite, suspensão e membros

1. Conta A, dona do agente "Teste", convida B. O toast diz "enviado por email", e B recebe o
   convite com o botão "Aceitar convite".
2. B aceita pelo botão do email. A recebe "B aceitou o convite".
3. A suspende o agente. A e B recebem "O agente Teste foi suspenso", cada um no seu email, sem
   cópia.
4. A reativa. Chega "voltou a atender".
5. A remove B. B recebe "Seu acesso ao agente Teste foi removido".
6. Convidar B de novo. B aceita e sai do agente. A recebe "B saiu do agente Teste".
7. Com um token inválido (`MailerSend__ApiToken=invalido`), convidar C. O convite é criado, o toast
   avisa "o email não pôde ser enviado; copie o link", e o link aparece para copiar.

## 4. Homologação

Depois do merge em `env/homolog`, com `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` cadastrado:

- os emails chegam com o assunto `[Homologação] …` e o remetente "AvaBot (Homologação)";
- todos os links apontam para `https://homolog.avabot.net` (FR-015).

Sem o secret, a pipeline continua passando, e o log da API mostra "envio desligado".

## 5. Produção

Só depois que o responsável:
1. verificar o domínio na MailerSend;
2. cadastrar `AVABOT_MAILERSEND_API_TOKEN`;
3. confirmar o deploy manual (`deploy-prod.yml`).

Repetir os passos 2 e 3 com contas reais de teste.
