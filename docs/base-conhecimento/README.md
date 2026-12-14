# Base de conhecimento dos produtos do AvaBot

Documentos em Markdown usados pela **Ava**, a assistente do próprio AvaBot, para responder visitantes
e clientes sobre o produto (feature 037). Este índice **não** é enviado à Ava.

**Created:** 2026-12-09
**Last Updated:** 2026-12-09

| Arquivo | Conteúdo |
|---|---|
| [01-visao-geral-avabot.md](01-visao-geral-avabot.md) | o que é o AvaBot, recursos, a Ava, como começar |
| [02-planos-e-precos.md](02-planos-e-precos.md) | preços, o que cada plano inclui, plano mínimo de cada recurso |
| [03-tokens-e-modelos-de-ia.md](03-tokens-e-modelos-de-ia.md) | tokens, pacotes avulsos, modelos da AvaBot ou chave própria |
| [04-pagamentos-e-assinatura.md](04-pagamentos-e-assinatura.md) | formas de pagamento, assinatura, upgrade, downgrade, conta congelada |
| [05-canais-de-atendimento.md](05-canais-de-atendimento.md) | página de chat, widget (instalação e aparência), Telegram, WhatsApp, coleta de dados |
| [06-agente-e-base-de-conhecimento.md](06-agente-e-base-de-conhecimento.md) | criar e configurar o agente, prompt, documentos, testes |
| [07-integracao-power-bi.md](07-integracao-power-bi.md) | Power BI: requisitos e configuração |
| [08-mcp-assistentes-de-ia.md](08-mcp-assistentes-de-ia.md) | MCP: o que faz, como conectar, segurança |
| [09-conta-membros-e-convites.md](09-conta-membros-e-convites.md) | cadastro, login, senha, membros e convites |
| [10-perguntas-frequentes.md](10-perguntas-frequentes.md) | perguntas frequentes |
| [11-protecao-e-teto-diario.md](11-protecao-e-teto-diario.md) | teto diário do atendimento, limites das conversas, avisos por e-mail, perguntas bloqueadas |

## Como manter

- Fonte dos valores: [`docs/PLANS.md`](../PLANS.md), [`docs/PAYMENTS.md`](../PAYMENTS.md) e
  [`docs/AI_MODELS.md`](../AI_MODELS.md). Quando preço, cota ou regra mudar, atualize aqui também.
- Escreva para o cliente: sem rotas de API, tabelas ou nomes de classes; nada de credenciais.
- Uma seção curta por assunto, com título claro: a busca recupera trechos, não o documento inteiro.
- Para publicar: pelo MCP do agente (`adicionar_documento`), removendo antes a versão anterior do
  mesmo arquivo (`listar_documentos` + `remover_documento`), ou pelo painel em Base de conhecimento.
