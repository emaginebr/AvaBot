# Feature Specification: Pagamentos sem expor o provedor (regras da skill pagamento-asaas)

**Feature Branch**: `038-payment-provider-neutrality`
**Created**: 2026-12-10
**Status**: Draft
**Input**: User description: "ajuste o projeto para seguir as regras da skill pagamento-asaas"

## Contexto

A skill `pagamento-asaas` define o padrão de pagamentos da empresa. O AvaBot já segue quase todas as
regras dela: checkout sem redirecionamento, cartão salvo com consentimento e token cifrado, liberação só
depois de conferir o pagamento no provedor, aviso de pagamento idempotente, conciliação, dados de
cartão nunca guardados e pagamento desligável (features 032 a 035).

A comparação com a skill mostrou estas diferenças:

| # | Regra da skill | Situação atual no AvaBot |
|---|---|---|
| D1 | O provedor não aparece em nenhum texto para o usuário | três textos do painel citam o provedor pelo nome ("Pagamentos processados pelo …", "referência segura do …") |
| D2 | Nenhuma página ou arquivo do provedor é aberto pelo navegador | o "Baixar boleto (PDF)" abre o arquivo no domínio do provedor, e a resposta da API traz esse endereço |
| D3 | Endereço público do aviso de pagamento neutro | o endereço que recebe os avisos tem o nome do provedor |
| D4 | Nomes de secrets neutros e padronizados | os secrets de chave e de token do aviso, em produção e homologação, têm o nome do provedor |
| D5 | Dados guardados com nomes neutros | os campos que guardam os identificadores do provedor (cliente, cobrança, assinatura, evento) têm o nome do provedor |
| D6 | Código do frontend sem o nome do provedor | comentários e descrições de tipos do frontend citam o provedor |
| D7 | Teste automático de neutralidade | não existe |

O resto da skill já é atendido e não muda.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O cliente paga sem ver qual é o provedor (Priority: P1)

O dono de um agente compra tokens ou assina um plano com PIX, boleto ou cartão. Em nenhum momento o
painel, o PDF do boleto baixado, as mensagens ou os emails mostram o nome do provedor de pagamentos, e
o navegador não acessa nenhum endereço dele.

**Why this priority**: é o objetivo da regra. Se uma falha do provedor for divulgada, o AvaBot não deve
ser identificável como alvo por quem usa ou inspeciona o site.

**Independent Test**: fazer uma compra com cada forma de pagamento em homologação, com as ferramentas
de desenvolvedor do navegador abertas, e conferir que nenhum texto, requisição ou resposta mostra o
nome, os identificadores ou o domínio do provedor.

**Acceptance Scenarios**:

1. **Given** o checkout aberto, **When** o dono vê o resumo do pedido, o formulário do cartão e o
   histórico de compras, **Then** os textos falam em "instituição de pagamento parceira" e não citam o
   provedor.
2. **Given** um boleto gerado, **When** o dono clica em "Baixar boleto (PDF)", **Then** o PDF é baixado
   do próprio AvaBot, sem abrir outra página nem acessar o domínio do provedor.
3. **Given** um pagamento com PIX, boleto ou cartão, **When** o painel consulta a situação, **Then**
   nenhuma resposta traz identificadores do provedor, endereços dele ou o nome dele.
4. **Given** um boleto que o provedor ainda não liberou para download, **When** o dono tenta baixar,
   **Then** vê "Boleto indisponível no momento. Tente de novo em instantes." e a linha digitável
   continua na tela.

---

### User Story 2 - Os avisos de pagamento chegam por um endereço neutro (Priority: P1)

O provedor avisa o AvaBot de cada pagamento por um endereço que não tem o nome dele. A liberação de
planos e tokens continua igual.

**Why this priority**: o endereço do aviso é público. Com o nome do provedor, ele revela qual provedor
o AvaBot usa.

**Independent Test**: com o aviso cadastrado no endereço novo em homologação, pagar um PIX e conferir
que o plano ou os tokens são liberados; enviar um aviso sem a credencial para o endereço novo e
receber a recusa.

**Acceptance Scenarios**:

1. **Given** o aviso cadastrado no endereço novo, **When** um pagamento é confirmado, **Then** o
   produto é liberado como hoje, uma única vez.
2. **Given** uma requisição sem a credencial do aviso, **When** ela chega ao endereço novo, **Then** é
   recusada sem processar nada.
3. **Given** o endereço antigo, **When** qualquer requisição chega a ele depois da publicação, **Then**
   ele não existe mais (não encontrado).
4. **Given** um aviso que se perdeu na troca de endereço, **When** a conciliação roda, **Then** o
   pagamento é reconhecido em até 30 minutos.

---

### User Story 3 - A equipe opera com nomes padronizados (Priority: P2)

Quem publica o AvaBot configura os secrets de pagamento com os nomes neutros do padrão da empresa, e
os dados guardados usam nomes neutros. As validações de ambiente (chave de produção só em produção,
chave de testes só em homologação) continuam valendo.

**Why this priority**: padroniza o AvaBot com os outros projetos e tira o nome do provedor de
configurações e dados que podem vazar. Não muda nada para o cliente.

**Independent Test**: publicar em homologação só com os secrets novos e conferir que o pagamento
funciona; publicar com uma chave de produção no secret de homologação e ver a publicação falhar.

**Acceptance Scenarios**:

1. **Given** os secrets com os nomes novos, **When** a publicação roda, **Then** o pagamento fica
   ligado no ambiente.
2. **Given** só os secrets com os nomes antigos, **When** a publicação roda, **Then** a publicação
   falha com uma mensagem que cita os nomes novos esperados, sem mostrar valores.
3. **Given** nenhum secret de pagamento, **When** a publicação roda, **Then** ela passa e o pagamento
   fica desligado, como hoje.
4. **Given** a base de dados existente, **When** a atualização é aplicada, **Then** todas as compras,
   assinaturas, cartões salvos e avisos continuam com seus identificadores, sem perda.

---

### User Story 4 - A neutralidade é verificada automaticamente (Priority: P3)

Os testes automáticos falham se o nome, os identificadores ou o domínio do provedor voltarem a
aparecer nas respostas do pagamento ou nos textos do painel.

**Why this priority**: impede que a regra seja quebrada sem perceber numa feature futura.

**Independent Test**: inserir o nome do provedor num texto do painel ou numa resposta e ver o teste
falhar.

**Acceptance Scenarios**:

1. **Given** as respostas do checkout, da assinatura, do histórico e da situação do pagamento, **When**
   os testes rodam, **Then** nenhuma contém o nome do provedor, os prefixos dos identificadores dele ou
   o domínio dele.
2. **Given** o código do painel, **When** os testes rodam, **Then** nenhum arquivo do painel contém o
   nome do provedor.

### Edge Cases

- Boleto gerado antes da atualização: o "Baixar boleto (PDF)" do histórico também passa a baixar pelo
  AvaBot.
- O provedor demora ou falha ao entregar o PDF: mensagem neutra, sem citar o provedor e sem
  redirecionar.
- Um membro (não dono) do agente baixa o boleto: pode, como hoje vê a linha digitável; quem não é
  membro recebe "não encontrado".
- Boleto pago, cancelado ou expirado: o download continua disponível enquanto o provedor tiver o
  arquivo; se não tiver, a mensagem de indisponível.
- Avisos enviados ao endereço antigo entre a publicação e o recadastro no painel do provedor: ficam sem
  resposta útil; a conciliação recupera os pagamentos.
- Publicação de homologação com o mesmo valor de produção nos secrets novos: continua recusada.
- Mensagens de erro vindas do provedor: continuam substituídas por mensagens fixas (já é assim).
- Registros internos do servidor (logs) podem continuar citando o provedor: não chegam ao cliente.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Nenhum texto exibido no painel, nas páginas públicas, nas mensagens de erro ou nos emails
  pode citar o provedor de pagamentos. Os textos que hoje o citam passam a dizer "instituição de
  pagamento parceira" (ex.: "Pagamentos processados por instituição de pagamento parceira, com
  certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no
  AvaBot.").
- **FR-002**: O PDF do boleto MUST ser entregue pelo próprio AvaBot, para os membros do agente da
  compra. A resposta do pagamento traz o endereço do AvaBot no lugar do endereço do provedor.
- **FR-003**: Se o PDF não puder ser obtido, o sistema MUST responder com a mensagem "Boleto
  indisponível no momento. Tente de novo em instantes.", sem citar o provedor.
- **FR-004**: Nenhuma resposta das rotas de pagamento, assinatura, histórico e cartão salvo pode trazer
  identificadores do provedor, endereços do domínio dele ou o nome dele.
- **FR-005**: O endereço que recebe os avisos de pagamento MUST ser neutro (`/api/webhooks/payments`) e
  o endereço antigo MUST deixar de existir. Autenticação, idempotência, conferência no provedor e
  resposta sempre positiva depois de autenticado continuam como hoje.
- **FR-006**: Os secrets de pagamento MUST seguir os nomes padronizados: `AVABOT_PAYMENT_API_KEY` e
  `AVABOT_PAYMENT_WEBHOOK_TOKEN` (produção) e `AVABOT_HOMOLOG_PAYMENT_API_KEY` e
  `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` (homologação). Continuam opcionais (sem eles, pagamento
  desligado).
- **FR-007**: A publicação MUST falhar, com mensagem que cita o nome esperado e nunca o valor, quando
  só existirem os secrets com os nomes antigos, quando a chave não for do ambiente ou quando os valores
  de homologação forem iguais aos de produção.
- **FR-008**: Os campos guardados que identificam o cliente, a cobrança, a assinatura e o evento no
  provedor MUST ter nomes neutros, preservando todos os valores existentes.
- **FR-009**: O código do painel não pode conter o nome do provedor (textos, nomes de tipos,
  comentários).
- **FR-010**: Testes automáticos MUST verificar FR-001, FR-004 e FR-009 e falhar se a regra for
  quebrada.
- **FR-011**: A documentação interna de pagamentos e de publicação MUST registrar o endereço novo do
  aviso, os nomes novos dos secrets e o passo de recadastrar o aviso no painel do provedor, em
  homologação e em produção.
- **FR-012**: O comportamento de cobrança, liberação, cartão salvo, assinatura e conciliação MUST
  continuar igual: nenhum valor, prazo ou regra muda.

### Key Entities

- **Identificadores no provedor**: os ids do cliente (no usuário), da cobrança (na compra), da
  assinatura e do evento recebido. Mudam só de nome, não de valor.
- **Secrets de pagamento**: chave de acesso e token do aviso, por ambiente.
- **Boleto**: o arquivo PDF de uma compra pendente ou concluída com boleto, entregue pelo AvaBot.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em compras de teste com PIX, boleto e cartão (novo e salvo), 0 ocorrências do nome, dos
  identificadores ou do domínio do provedor nos textos do painel e nas respostas vistas pelo navegador.
- **SC-002**: 0 requisições do navegador a domínios do provedor durante todo o checkout, inclusive o
  download do boleto.
- **SC-003**: 100% dos pagamentos confirmados no Sandbox depois da troca de endereço são liberados, em
  até 10 segundos pelo aviso ou em até 30 minutos pela conciliação.
- **SC-004**: 100% das compras, assinaturas, cartões salvos e avisos existentes continuam com os mesmos
  identificadores depois da atualização.
- **SC-005**: A publicação de homologação com uma chave de produção falha em 100% das tentativas.
- **SC-006**: Os testes de neutralidade falham quando o nome do provedor é inserido num texto do painel
  ou numa resposta de pagamento.

## Assumptions

- **Fora do escopo**: o que a skill aponta como exposição que não dá para eliminar (o código PIX e o
  boleto identificam a instituição recebedora; o nome do cabeçalho de credencial do aviso é definido
  pelo provedor) e os registros internos do servidor, que podem citar o provedor.
- **Código interno do servidor**: a camada de integração continua com o nome do provedor, como manda a
  skill `dotnet-asaas`, incluindo a seção de configuração e as variáveis do container. Só os nomes dos
  secrets da publicação mudam.
- **Chave de cifragem**: o cartão salvo continua cifrado com a chave já usada para as credenciais de
  integrações (a skill permite reutilizar). O secret dela não é renomeado, para não arriscar tornar
  ilegíveis os segredos e cartões guardados.
- **Troca dos secrets e recadastro do aviso**: são ações do responsável pela conta, nos dois ambientes,
  feitas no momento da publicação: criar os secrets novos com os mesmos valores, apagar os antigos e
  trocar o endereço do aviso no painel do provedor. A conciliação cobre os avisos perdidos nesse
  intervalo.
- **Sem período de transição** no endereço antigo do aviso: ele sai na mesma publicação, porque manter
  os dois prolongaria a exposição, e a conciliação já recupera os avisos perdidos.
- **Documentos internos** (`docs/`, `specs/`, `deploy/`) podem continuar citando o provedor: não são
  publicados no site.
- As limitações já conhecidas (trava de compra por processo, rotina diária sem marca persistente)
  continuam fora do escopo.
