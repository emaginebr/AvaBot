# Feature Specification: Base de conhecimento dos produtos do AvaBot

**Feature Branch**: `037-product-knowledge-base`
**Created**: 2026-12-09
**Status**: Draft
**Input**: User description: "Crie uma base de conhecimento sobre os produtos do AvaBot e grave na pasta docs/base-conhecimento em formato markdown. Depois suba para o Ava homologação pelo MCP já configurado"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Visitante tira dúvidas sobre o AvaBot com a Ava (Priority: P1)

Um visitante do site conversa com a Ava (o agente do próprio AvaBot) e pergunta o que é o AvaBot,
quanto custa cada plano, o que cada plano inclui, como funcionam os tokens de IA, como pagar e em
quais canais o agente atende. A Ava responde com as informações corretas e atuais dos produtos.

**Why this priority**: é o objetivo da base: a Ava só responde bem sobre o produto se tiver o
conteúdo na base de conhecimento.

**Independent Test**: com os documentos na base da Ava em homologação, perguntar "Quanto custa o
plano Pro?" e "Qual plano tem Power BI?" no teste do agente e conferir a resposta com o catálogo.

**Acceptance Scenarios**:

1. **Given** a base carregada, **When** o visitante pergunta o preço de um plano, **Then** a Ava
   informa o preço mensal e o anual corretos.
2. **Given** a base carregada, **When** o visitante pergunta qual o plano mínimo para um recurso
   (Telegram, WhatsApp, MCP, Power BI), **Then** a Ava indica o plano correto.
3. **Given** a base carregada, **When** o visitante pergunta algo que a base não cobre, **Then** a
   Ava não inventa valores nem prazos.

---

### User Story 2 - Cliente tira dúvidas de uso do painel (Priority: P2)

Um cliente já cadastrado pergunta como criar o agente, subir documentos, ligar o Telegram, comprar
tokens, trocar de plano, convidar membros ou o que acontece quando o plano vence.

**Why this priority**: reduz o suporte manual depois da venda.

**Independent Test**: perguntar "Como compro mais tokens?" e "O que acontece se eu não pagar a
renovação?" e conferir com as regras do produto.

**Acceptance Scenarios**:

1. **Given** a base carregada, **When** o cliente pergunta como trocar de plano, **Then** a Ava
   explica upgrade (crédito proporcional, cobrança na hora) e downgrade (no fim do período pago).
2. **Given** a base carregada, **When** o cliente pergunta sobre conta congelada, **Then** a Ava
   explica que o agente para em todos os canais e volta ao pagar, sem perder dados.

---

### User Story 3 - Equipe mantém a base versionada no repositório (Priority: P3)

A equipe encontra os documentos em `docs/base-conhecimento/`, edita quando o produto muda e sobe
de novo para a Ava.

**Independent Test**: os arquivos existem na pasta, em Markdown, um por tema, com um índice.

**Acceptance Scenarios**:

1. **Given** a pasta no repositório, **When** alguém abre o índice, **Then** encontra a lista dos
   documentos e o que cada um cobre.

### Edge Cases

- Recurso com integração temporariamente indisponível (WhatsApp): a base informa a situação em vez
  de prometer o funcionamento.
- Assuntos sem regra definida (reembolso, contrato, SLA, contato comercial): a base não cria regra;
  orienta a falar com a equipe pelo site.
- Documento com erro de processamento na Ava: é reenviado ou reprocessado até ficar pronto.
- A base já ter documentos com o mesmo nome: os antigos são substituídos, sem duplicar conteúdo.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A base MUST ficar em `docs/base-conhecimento/`, em arquivos Markdown, um por tema, com
  um índice (`README.md`) que não é enviado à Ava.
- **FR-002**: A base MUST cobrir: visão geral do produto; planos, preços e o que cada um inclui;
  tokens de IA e modelos; pagamentos e assinatura; canais de atendimento; criação e configuração do
  agente e base de conhecimento; Power BI; MCP; conta, membros e convites; perguntas frequentes.
- **FR-003**: Todos os valores (preços, cotas, prazos, limites) MUST ser os vigentes no produto na
  data da criação, conferidos com a documentação técnica do repositório.
- **FR-004**: O texto MUST ser escrito para clientes e visitantes, em português, sem detalhes de
  implementação (nomes de tabelas, rotas de API, classes).
- **FR-005**: A base MUST NOT conter credenciais, dados pessoais nem informações internas de
  infraestrutura.
- **FR-006**: Cada documento MUST ser enviado à base de conhecimento do agente Ava do ambiente de
  homologação e ficar com a situação "pronto".
- **FR-007**: A Ava de homologação MUST responder corretamente a perguntas de teste sobre preço,
  plano mínimo de recurso e compra de tokens depois do envio.

### Key Entities

- **Documento da base**: um arquivo Markdown por tema, com título e seções curtas, independentes
  entre si (cada seção faz sentido sozinha quando recuperada pela busca).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos documentos temáticos aparecem como prontos na base da Ava de homologação.
- **SC-002**: Em pelo menos 5 perguntas de teste sobre preços, recursos e tokens, a Ava responde
  com os valores corretos em todas.
- **SC-003**: Nenhum valor da base diverge do catálogo de planos e pacotes vigente.

## Assumptions

- "Produtos do AvaBot" = a plataforma AvaBot (agentes de IA com base de conhecimento), seus planos,
  pacotes de tokens e integrações.
- O público da base são visitantes e clientes; a documentação técnica continua em `docs/*.md`.
- O MCP `avabot_homolog` já está configurado com um token do agente Ava (plano Max, com MCP).
- O WhatsApp aparece como recurso do plano, mas a integração está temporariamente indisponível; a
  base informa isso.
- Políticas não definidas no produto (reembolso, contrato, contato comercial) ficam fora da base.
