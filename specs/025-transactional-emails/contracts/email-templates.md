# Contrato dos modelos de email

## Pasta

```text
backend/AvaBot.Application/EmailTemplates/
├── README.md                 # como editar, campos de cada modelo, como testar
├── _layout.html              # moldura visual: logo, cores AvaBot, rodapé; recebe {{content}} e {{title}}
├── _layout.txt               # moldura do texto puro: assinatura e rodapé; recebe {{content}}
├── welcome/
│   ├── subject.txt
│   ├── body.html
│   └── body.txt
├── password-reset/           # (mesmos 3 arquivos)
├── password-changed/
├── agent-invite/
├── invite-accepted/
├── agent-suspended/
├── agent-reactivated/
├── member-removed/
└── member-left/
```

No `AvaBot.Application.csproj`:

```xml
<ItemGroup>
  <EmbeddedResource Include="EmailTemplates\**\*.html;EmailTemplates\**\*.txt" />
</ItemGroup>
```

O `AvaBot.Application.csproj` define `LogicalName="EmailTemplates/%(RecursiveDir)%(Filename)%(Extension)"`,
então o nome do recurso é `EmailTemplates/<pasta>/<arquivo>`, com a pasta sem alteração (o hífen
fica). O renderizador troca `\` por `/` (build no Windows) e procura o recurso por esse nome, a
partir do valor do enum `EmailTemplate`.

## Sintaxe

- Campo: `{{nomeDoCampo}}`, só letras e números, em camelCase. Não há laços, condicionais nem
  filtros.
- `{{{nomeDoCampo}}}`, com três chaves, insere o valor **sem** codificar. É reservado ao `content`
  da moldura e nunca usado com dado de pessoa.
- `subject.txt` tem uma linha só. O `Email:SubjectPrefix` do ambiente entra antes do assunto
  (homologação: `[Homologação] `).
- O título do HTML (`{{title}}`) é o assunto já renderizado.

## Codificação (FR-014)

| Destino | Tratamento do valor |
|---|---|
| `body.html` e `_layout.html` | `WebUtility.HtmlEncode` em todo `{{campo}}`, inclusive em `href` (as URLs são montadas pelo `EmailLinkBuilder` e também passam pela codificação) |
| `body.txt` e `_layout.txt` | sem codificação. É texto puro. |
| `subject.txt` | sem codificação. `\r` e `\n` são removidos do valor, para não injetar cabeçalho. |

Exemplo: um agente chamado `<script>alert(1)</script>` aparece no HTML como
`&lt;script&gt;alert(1)&lt;/script&gt;`.

## Erros

O renderizador lança `EmailTemplateException` quando:
- falta um arquivo do modelo;
- o modelo usa um campo que não foi informado;
- sobra `{{` sem fechar.

No envio em segundo plano, o erro é registrado e o email descartado, e a ação principal já terminou.
No convite, o resultado vira `emailStatus: "failed"`.

## Teste de contrato (`EmailTemplateRendererTest`)

Para **cada** valor do enum `EmailTemplate`, o teste:
1. renderiza com os campos de exemplo da tabela do data-model;
2. confere que nenhum `{{` sobrou no assunto, no HTML e no texto;
3. confere que cada campo obrigatório do modelo aparece no HTML e no texto;
4. confere que um valor com `<script>` sai codificado no HTML e cru no texto;
5. confere que tirar um campo dos dados lança `EmailTemplateException`.

## Visual

- **Largura e montagem**: o layout tem 600 px de largura, feito com tabelas, CSS **inline** e fontes
  de sistema, para funcionar no Gmail e no Outlook.
- **Botão**: um por email, com a cor primária do painel. Abaixo do botão vai o link em texto, para
  clientes que bloqueiam botões.
- **Rodapé**: "Você recebeu este email porque tem uma conta no AvaBot." e o endereço do painel.
- **Imagens**: nenhuma externa obrigatória. O logo é o texto "AvaBot" estilizado, para não
  depender de imagem bloqueada.
- **Idioma**: pt-BR, com acentuação.

## Conteúdo de cada email

| Modelo | Assunto | Ação no corpo |
|---|---|---|
| `welcome` | Bem-vindo ao AvaBot | Botão "Abrir o painel" (`panelUrl`) e três passos: criar o agente, enviar documentos e publicar no site ou no Telegram |
| `password-reset` | Redefina sua senha do AvaBot | Botão "Definir senha nova" (`resetUrl`) e "o link vale por {{validityMinutes}} minutos e só pode ser usado uma vez; se não foi você, ignore este email" |
| `password-changed` | Sua senha do AvaBot foi alterada | Data e hora (`changedAt`) e "se não foi você, recupere a senha agora" (`forgotUrl`) |
| `agent-invite` | {{inviterName}} convidou você para administrar o agente {{agentName}} | Botão "Aceitar convite" (`acceptUrl`), validade (`expiresAt`) e "entre ou crie a conta com este email" |
| `invite-accepted` | {{memberName}} aceitou o convite para o agente {{agentName}} | Botão "Ver membros" (`membersUrl`) |
| `agent-suspended` | O agente {{agentName}} foi suspenso | Quem suspendeu e quando, "parou de atender no site, no widget, no Telegram e no WhatsApp; os dados foram mantidos" e "só o dono pode reativar" (`settingsUrl`) |
| `agent-reactivated` | O agente {{agentName}} voltou a atender | Quem reativou e quando (`settingsUrl`) |
| `member-removed` | Seu acesso ao agente {{agentName}} foi removido | Quem removeu. Nenhum botão. |
| `member-left` | {{memberName}} saiu do agente {{agentName}} | Botão "Ver membros" (`membersUrl`) |

Os nomes usados no assunto, como `inviterName` e `agentName`, entram crus no assunto e codificados
no corpo HTML.
