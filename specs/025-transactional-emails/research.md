# Research: Emails transacionais (MailerSend)

**Feature**: 025-transactional-emails | **Date**: 2026-12-06

Cada decisão vem no formato Decisão / Motivo / Alternativas.

## R1. Cliente da MailerSend

- **Decisão**: seguir a skill `dotnet-mailersend`, chamando a API REST v1 direto, com
  `IHttpClientFactory`:
  - `MailerSendSettings` via `IOptions`, na seção `MailerSend`;
  - DTOs em snake_case;
  - `IMailerSendAppService` em `AvaBot.Infra.Interfaces/AppServices`, implementado por
  `MailerSendAppService` em `AvaBot.Infra/AppServices`;
  - toda falha vira `MailerSendException`.

  Só o envio simples (`POST email`) entra. Bulk, templates do painel, agendamento e anexos ficam
  de fora, porque nenhum email da feature precisa deles.
- **Motivo**:
  - não existe SDK oficial para .NET, e a skill proíbe pacotes de comunidade e o zTools;
  - o `HttpClient` já é usado no projeto (WPP Connect, Power BI, OpenAI), então não entra
    dependência nova.
- **Alternativas**:
  - SMTP da MailerSend: exigiria outra credencial e não devolve `x-message-id` nem os avisos de
    supressão;
  - pacote de comunidade: proibido pela skill.

## R2. Modelos de email: onde ficam e como são montados

- **Decisão**: a pasta é `backend/AvaBot.Application/EmailTemplates/`.
  - Cada email tem uma subpasta com três arquivos: `subject.txt`, `body.html` e `body.txt`.
  - A moldura comum (logo, cores, rodapé) fica em `_layout.html` e `_layout.txt`.
  - Os arquivos entram como **EmbeddedResource** no assembly.
  - Um `EmailTemplateRenderer` próprio troca os campos `{{nome}}`:
    - no HTML, com `WebUtility.HtmlEncode`;
    - no texto e no assunto, sem codificação, com quebras de linha removidas do assunto.
  - Um campo sem valor é erro (exceção), nunca string vazia.
  - Um teste percorre todos os modelos com os dados de exemplo e acusa campo faltando, campo
    sobrando ou `{{` não resolvido.
- **Motivo**:
  - o usuário pediu uma pasta de modelos no projeto (FR-013);
  - EmbeddedResource segue junto com a imagem Docker sem cópia extra no Dockerfile e funciona igual
    nos testes;
  - o renderizador próprio tem poucas linhas e garante a codificação de toda variável (FR-014),
    sem dependência nova.
- **Alternativas**:
  - templates no painel da MailerSend (`template_id` + `personalization`): os modelos sairiam do
    repositório, contra o pedido;
  - Razor ou Scriban: dependência nova para trocar meia dúzia de campos;
  - arquivos copiados para o output (`CopyToOutputDirectory`): dependem do diretório de trabalho
    no container e nos testes.

## R3. Envio síncrono ou em segundo plano

- **Decisão**: uma fila em memória, `Channel<EmailMessage>` limitado a 1000 itens, consumida por
  um `BackgroundService` (`EmailDispatchBackgroundService`).
  - **Na fila**: todos os avisos e o email de recuperação.
  - **Na própria requisição**: só o **convite**, porque o painel precisa dizer se o email saiu
    (FR-007).
  - **Falhas transitórias** (`MailerSendException.IsTransient`, ou seja 429, 5xx e timeout): o
    worker tenta até 3 vezes, esperando `RetryAfterSeconds` (no máximo 60 s) ou 5 s.
  - **422 e 401/403**: não há nova tentativa.
  - **Fila cheia**: o email é descartado com log de aviso, e a ação principal segue.
- **Motivo**:
  - a ação principal nunca espera o provedor (FR-016, SC-005);
  - na recuperação, a resposta tem o mesmo tempo exista ou não a conta, sem revelar contas pelo
    tempo de resposta (FR-002, SC-002);
  - a suspensão com vários membros não fica presa a N chamadas HTTP.
- **Limitação aceita**: emails na fila se perdem se o pod reiniciar. São avisos, e o volume é
  baixo. Uma fila persistente fica para quando houver necessidade.
- **Alternativas**:
  - tudo síncrono: a suspensão ficaria lenta, e a recuperação revelaria pelo tempo se a conta
    existe;
  - tabela de outbox no banco: mais robusta, mas exige migração, worker com polling e limpeza,
    desproporcional para avisos.

## R4. Link de recuperação de senha

- **Decisão**: tabela `avabot_password_resets`, descrita no data-model.
  - **Token**: `avabot_pwd_` + 32 bytes aleatórios em base64url, o mesmo formato dos convites.
  - **Banco**: só o hash SHA-256 (FR-003). Não há cópia cifrada, porque ninguém precisa rever o
    link.
  - **Validade**: 1 hora.
  - **Um pedido novo**: marca como cancelados os pendentes da mesma conta.
  - **Uso**: o token só vale uma vez (status `Used`).
  - **Link**: `{App:PublicUrl}/redefinir-senha#<token>`. O token vai no **fragmento** (`#`), que o
    navegador não envia ao servidor, então ele não aparece nos logs do ingress, do nginx nem da
    Cloudflare. O frontend lê o fragmento e envia no corpo do `POST`.
- **Motivo**:
  - é o padrão de token já aprovado na feature 023;
  - o fragmento fecha o vazamento por logs de acesso;
  - o convite continua em `/convite/<token>`, sem mudança, porque está na constitution e já é usado.
- **Alternativas**:
  - token no caminho, como o convite: fica em logs de terceiros;
  - token assinado, sem tabela (JWT): não dá para garantir uso único nem invalidar os anteriores
    sem estado.

## R5. Limite de pedidos de recuperação

- **Decisão**: no máximo 3 links criados por conta na última hora, contados na própria tabela
  (`created_at > agora - 1h`). Pedidos acima disso respondem a mesma mensagem neutra e não geram
  token nem email (FR-005).
  - Um email sem conta não gera nada, então não precisa de contador.
  - Um limite por IP fica fora: a API está atrás do Cloudflare e o ganho é pequeno com o limite
    por conta.
- **Motivo**: o limite sobrevive a reinícios e funciona com mais de uma réplica, sem estado novo.
- **Alternativas**: `IMemoryCache`, como no bloqueio do login. Zera no reinício e não é
  compartilhado entre réplicas.

## R6. Endereço público dos links

- **Decisão**: uma chave nova, `App:PublicUrl` (env `App__PublicUrl`), lida por um
  `EmailLinkBuilder`.
  - Padrão no `appsettings.json`: `https://avabot.net`.
  - `appsettings.Homolog.json`: `https://homolog.avabot.net`.
  - Development e Docker: `http://localhost:5173`, onde o frontend roda com `npm run dev`. O
    compose local não tem frontend.

  O `/` final é removido.
- **Motivo**: os links seguem o ambiente (FR-015). Repete a solução do `Telegram:WebhookBaseUrl` da
  feature 024.
- **Alternativas**: deduzir o endereço do `Host` da requisição. Não funciona no worker em segundo
  plano e é manipulável por cabeçalho.

## R7. Envio desligado e ambientes sem token

- **Decisão**: com `MailerSend:ApiToken` vazio, o envio fica desligado. O dispatcher registra
  "email não enviado: envio desligado" com o tipo e o id do usuário, sem link nem token, e a ação
  segue. A API sobe normalmente.
  - Em homologação o remetente é outro: `FromName` = "AvaBot (Homologação)".
  - O assunto ganha o prefixo de `Email:SubjectPrefix` (`[Homologação] `).
- **Motivo**: Development e testes não precisam de token (FR-016, edge case "ambiente sem envio").
  Em homologação, o email deixa claro que não é produção.
- **Alternativas**: exigir o token na subida. Isso derrubaria Development e qualquer ambiente
  ainda sem conta na MailerSend.

## R8. Convite renovado

- **Decisão**: manter o comportamento da feature 023. Renovar um convite pendente estende a validade
  e mantém o **mesmo link**. O email é reenviado com esse link. A spec (US2, cenário 2) foi ajustada:
  "um novo email é enviado com o link, e a validade é renovada".
- **Motivo**:
  - um link já copiado e enviado por outro canal (WhatsApp, por exemplo) continua funcionando;
  - a feature 023 definiu isso de propósito, e trocar o token mudaria o contrato já testado.
- **Alternativas**: gerar um token novo na renovação. Quebraria links já repassados, sem ganho de
  segurança, porque o convite ainda exige o email certo.

## R9. Registro dos envios

- **Decisão**: log estruturado, sem tabela.
  - O log tem o tipo do email, o id do usuário (ou o email mascarado, `r***@dominio`, quando não há
    usuário), o resultado (enviado, desligado ou falhou), o `x-message-id`, o status HTTP e se a
    falha é transitória.
  - Nunca entram o token, o link nem o corpo.
- **Motivo**:
  - atende o "registro de envio" da spec (FR-016) com o que o suporte já consulta (`kubectl logs`);
  - o painel da MailerSend guarda o histórico completo, pelo `x-message-id`.
- **Alternativas**: uma tabela `avabot_email_logs`. Seria mais um dado pessoal persistido e
  precisaria de limpeza, sem tela que o use.

## R10. Sessões abertas após redefinir a senha

- **Decisão**: fora do escopo. Os JWT emitidos antes continuam válidos até expirar, porque o projeto
  não tem revogação de token. O email de "senha trocada" orienta a recuperar a senha se não foi a
  pessoa. Isso fica registrado como limitação conhecida na documentação.
- **Motivo**: a revogação exige versão de token por usuário, checada em toda requisição. Isso é
  uma mudança na autenticação da feature 016, maior que esta feature.
- **Alternativas**: um campo `security_stamp` no usuário, comparado no `OnTokenValidated`. Fica
  como evolução.

## R11. Emenda da constitution

- **Decisão**: emenda MINOR, de 2.2.0 para 2.3.0, via `/speckit.constitution`. Ela inclui:
  - `dotnet-mailersend` nas skills de apoio do backend;
  - os endpoints `POST auth/password/forgot` e `POST auth/password/reset` na tabela de
    autenticação;
  - a regra do token de recuperação: só hash, no fragmento do link, nunca logado;
  - as variáveis `MailerSend__ApiToken`, `MailerSend__FromEmail`, `MailerSend__FromName`,
    `App__PublicUrl` e `Email__SubjectPrefix`;
  - os secrets `AVABOT_MAILERSEND_API_TOKEN` e `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN`;
  - a pasta `EmailTemplates/`.
- **Motivo**: a constitution lista os endpoints de autenticação, as variáveis e os secrets. Sem a
  emenda, a feature fica fora dela.
- **Alternativas**: nenhuma. Mudanças na constitution só entram por emenda.

## R12. Secrets na pipeline

- **Decisão**:
  - **Produção**: `AVABOT_MAILERSEND_API_TOKEN` vira `MailerSend__ApiToken`. É **opcional**: sem
    ele, o envio fica desligado.
  - **Homologação**: `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN`, também opcional. Entra na trava de
    "não pode ser igual ao de produção" da feature 024 quando os dois estão preenchidos. A
    MailerSend permite criar vários tokens para o mesmo domínio.
  - **Remetente e URL pública**: ficam nos `appsettings.{Ambiente}.json`, porque não são secretos.
- **Motivo**:
  - segue o padrão de secrets `AVABOT_*` e o isolamento de homologação;
  - um token próprio por ambiente permite revogar um sem afetar o outro.
- **Alternativas**: token obrigatório. Isso bloquearia o deploy antes de a conta da MailerSend
  existir.
