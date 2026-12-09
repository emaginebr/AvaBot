# Modelos de email

Cada email do AvaBot tem uma pasta aqui (feature 025). Para mudar um texto, edite o arquivo da pasta
e publique de novo: a lógica de envio não muda. A lista de emails e a configuração estão em
[`docs/EMAILS.md`](../../../docs/EMAILS.md).

```text
EmailTemplates/
├── _layout.html        # moldura visual: logo, cores, rodapé
├── _layout.txt         # moldura do texto puro: assinatura e rodapé
└── <email>/
    ├── subject.txt     # uma linha
    ├── body.html       # conteúdo visual (entra na moldura)
    └── body.txt        # conteúdo em texto puro (entra na moldura)
```

Os arquivos `.html` e `.txt` vão embutidos na API (`EmbeddedResource` no `AvaBot.Application.csproj`).
Uma pasta nova só funciona com o valor correspondente no enum `EmailTemplate`
(`Services/Email/EmailTemplate.cs`).

## Sintaxe

- `{{campo}}` insere um valor. O nome tem só letras e números, em camelCase.
  - No HTML, o valor é codificado (`<` vira `&lt;`), então um nome com `<script>` aparece como texto.
  - No texto puro e no assunto, entra como está. No assunto, as quebras de linha são removidas.
- `{{{content}}}` (três chaves) insere o corpo **sem** codificar. Só existe nas molduras.
- Não há laços, condicionais nem includes. O botão é um trecho de HTML repetido em cada modelo.
- Um campo usado no modelo e não informado é erro: o email não sai e o log registra
  `Campo '<nome>' sem valor`.

Campos que todo modelo pode usar: `appName` (AvaBot), `appUrl` (endereço do ambiente) e `year`.
A moldura HTML também recebe `title`, que é o assunto.

## Campos de cada modelo

| Pasta | Campos |
|---|---|
| `welcome` | `userName`, `panelUrl` |
| `password-reset` | `userName`, `resetUrl`, `validityMinutes` |
| `email-verification` | `userName`, `code`, `validityMinutes` (feature 036: código de 6 dígitos; nunca vai para o log) |
| `password-changed` | `userName`, `changedAt`, `forgotUrl` |
| `agent-invite` | `agentName`, `inviterName`, `acceptUrl`, `expiresAt` |
| `invite-accepted` | `inviterName`, `memberName`, `memberEmail`, `agentName`, `membersUrl` |
| `agent-suspended` | `userName`, `agentName`, `actorName`, `changedAt`, `settingsUrl` |
| `agent-reactivated` | `userName`, `agentName`, `actorName`, `changedAt`, `settingsUrl` |
| `member-removed` | `userName`, `agentName`, `actorName` |
| `member-left` | `ownerName`, `memberName`, `memberEmail`, `agentName`, `membersUrl` |
| `plan-changed` | `userName`, `agentName`, `changeLabel`, `fromPlan`, `toPlan`, `cycleLabel`, `amountLabel`, `featuresSummary`, `actorName`, `changedAt`, `planUrl`, `purchasesUrl` |
| `tokens-purchased` | `userName`, `agentName`, `tokensLabel`, `extraBalanceLabel`, `actorName`, `purchasedAt`, `planUrl`, `purchasesUrl` |

As datas (`changedAt`, `expiresAt`, `purchasedAt`) chegam prontas, no horário de Brasília: `06/12/2026 às 14:30`.
Os links (`*Url`) já vêm com o endereço do ambiente (`App:PublicUrl`).

## Regras visuais

- Largura de 600 px, feita com tabelas e CSS **inline**, com fontes de sistema, para funcionar no
  Gmail e no Outlook.
- Um botão por email, na cor `#1f45f1`, e abaixo dele o link em texto, para clientes que bloqueiam
  botões.
- Sem imagens externas: o logo é o texto "AvaBot" na cor `#3668fc`.
- pt-BR, com acentuação.

## Testar

```bash
cd backend
dotnet test AvaBot.Tests --filter EmailTemplateRendererTest
```

O teste monta todos os modelos com valores de exemplo e confere que:
- nenhum `{{` sobra;
- todo campo da tabela aparece no HTML e no texto;
- um `<script>` sai codificado no HTML e cru no texto;
- tirar um campo dá erro;
- cada pasta corresponde a um valor do enum.

Para ver um email de verdade, rode a API com um token de teste (`MailerSend__ApiToken`) e dispare a
ação, como mostra `specs/025-transactional-emails/quickstart.md`.
