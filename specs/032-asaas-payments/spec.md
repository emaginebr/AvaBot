# Feature Specification: Pagamento de planos e tokens (PIX, boleto e cartão)

**Feature Branch**: `032-asaas-payments`  
**Created**: 2026-12-08  
**Status**: Draft  
**Input**: User description: "Implemente o pagamento usando a skill dotnet-asaas: pagamento por PIX, boleto, cartão de crédito e débito; o pagamento por crédito e débito não deve direcionar para o Asaas; não deve armazenar nem gerar log com dados sensíveis como número de cartão; o valor dos pacotes de token deve ser calculado com o custo de 20 milhões de tokens a 6 dólares, multiplicado por 3."

## Clarifications

### Session 2026-12-08

- Q: Como converter o preço em dólar para reais? → A: cotação fixa numa configuração, ajustada à mão (padrão R$ 5,50 por dólar).
- Q: Como tratar o cartão de débito, que no Asaas só funciona na página de pagamento dele? → A: fica de fora por enquanto. As formas são PIX, boleto e cartão de crédito.
- Q: O que é cobrado na troca de plano? → A: uma assinatura recorrente, que cobra sozinha a cada mês ou ano.

## Contexto

Hoje (feature 031), a troca de plano e a compra de tokens são aplicadas na hora. O sistema grava a compra
no histórico com a situação "Sem cobrança" e envia um email avisando que nada foi cobrado. Esta feature
passa a cobrar de verdade. Nesta spec, "o provedor" é o serviço de pagamentos escolhido pelo produto.

- **Formas de pagamento**: PIX, boleto e cartão de crédito. O cartão de débito fica de fora por enquanto:
  no Asaas ele só funciona na página de pagamento do provedor, o que contraria a regra de não
  redirecionar.
- **Sem redirecionamento**: no cartão, a pessoa preenche os dados no próprio painel do AvaBot e nunca é
  levada a uma página do provedor.
- **Sem crédito antes do pagamento**: o plano ou os tokens só são liberados depois que o pagamento é
  confirmado.

### Preço dos pacotes de tokens

O custo de referência é de US$ 6,00 por 20 milhões de tokens, ou seja, US$ 0,30 por milhão. O preço de
venda é três vezes o custo: **US$ 0,90 por milhão de tokens**.

| Pacote | Custo (US$) | Preço (US$) |
|---|---|---|
| 1 milhão | 0,30 | **0,90** |
| 5 milhões | 1,50 | **4,50** |
| 10 milhões | 3,00 | **9,00** |

O valor cobrado é em reais, pela **cotação fixa** guardada na configuração e ajustada à mão (padrão
R$ 5,50 por dólar), arredondada para o centavo:

| Pacote | Preço (US$) | Preço com R$ 5,50 |
|---|---|---|
| 1 milhão | 0,90 | R$ 4,95 |
| 5 milhões | 4,50 | R$ 24,75 |
| 10 milhões | 9,00 | R$ 49,50 |

O Asaas não aceita cobranças abaixo de R$ 5,00. Um pacote abaixo desse mínimo aparece indisponível, com o
motivo, até a cotação ou os pacotes mudarem.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Comprar tokens com PIX (Priority: P1)

O dono do agente escolhe um pacote de tokens e paga com PIX. O painel mostra o QR Code e o código "copia e
cola", com o valor em reais. Quando o pagamento é confirmado, os tokens entram no saldo avulso do agente,
a compra aparece como "Paga" no histórico e o dono recebe o email de compra.

**Why this priority**: é o caminho mais simples e mais usado no Brasil e já gera receita. Também prova o
fluxo completo: cobrança, confirmação, crédito e histórico.

**Independent Test**: no ambiente de testes do provedor, comprar 5 milhões de tokens com PIX, simular o
pagamento e ver o saldo avulso subir 5 milhões e a compra aparecer como "Paga".

**Acceptance Scenarios**:

1. **Given** um agente do dono, **When** ele escolhe o pacote de 5 milhões e PIX, **Then** o painel mostra
   o valor em reais, o QR Code, o código copia e cola e a validade, e a compra aparece no histórico como
   "Aguardando pagamento".
2. **Given** um PIX gerado, **When** o provedor confirma o pagamento, **Then** os tokens entram no saldo
   avulso uma única vez, a compra passa a "Paga" e o email de compra é enviado.
3. **Given** um PIX gerado, **When** a validade expira sem pagamento, **Then** a compra passa a "Expirada"
   e nenhum token é creditado.
4. **Given** a confirmação do mesmo pagamento chega duas vezes, **When** o sistema processa a segunda,
   **Then** nada muda: os tokens não são creditados de novo.
5. **Given** a tela do PIX aberta, **When** o pagamento é confirmado, **Then** a tela mostra "Pagamento
   confirmado" sem a pessoa precisar recarregar a página.

---

### User Story 2 - Pagar com cartão de crédito sem sair do painel (Priority: P1)

O dono escolhe cartão de crédito e preenche, no próprio painel, o número, o nome impresso, a validade, o
código de segurança e os dados do titular (CPF ou CNPJ, email, CEP, número do endereço e telefone). O
pagamento é processado sem abrir nenhuma página do provedor. Se for aprovado, o crédito é liberado na
hora. Se for recusado, o painel mostra uma mensagem clara e permite tentar de novo ou trocar a forma de
pagamento.

**Why this priority**: o cartão aprova na hora e é a forma preferida de quem já está decidido. A exigência
de não sair do painel é explícita.

**Independent Test**: no ambiente de testes, pagar um pacote com um cartão de teste aprovado e ver o
crédito na hora. Depois, repetir com um cartão de teste recusado e ver a mensagem de recusa, sem crédito.

**Acceptance Scenarios**:

1. **Given** o formulário de cartão preenchido com um cartão válido, **When** o dono confirma, **Then** o
   pagamento é aprovado sem redirecionamento, o crédito é liberado e a compra aparece como "Paga".
2. **Given** um cartão recusado, **When** o dono confirma, **Then** o painel mostra "Pagamento recusado
   pelo emissor do cartão" (sem detalhes do cartão), nada é creditado e a compra fica como "Recusada".
3. **Given** qualquer pagamento com cartão, **When** se consulta o banco de dados, os logs ou o histórico,
   **Then** não aparece o número do cartão, o código de segurança nem a validade. No máximo aparecem a
   bandeira e os 4 últimos dígitos, só no histórico.
4. **Given** um campo do cartão inválido (número que não passa na verificação de dígito, validade
   vencida, CPF inválido), **When** o dono tenta pagar, **Then** o painel aponta o campo antes de enviar.

---

### User Story 3 - Pagar com boleto (Priority: P2)

O dono escolhe boleto. O painel mostra a linha digitável, o link para baixar o PDF e o vencimento. Quando
o pagamento é compensado, o crédito é liberado e o dono recebe o email.

**Why this priority**: atende empresas que só pagam por boleto. A compensação leva até 3 dias úteis, por
isso fica atrás do PIX e do cartão.

**Independent Test**: no ambiente de testes, gerar um boleto, simular o pagamento e ver o crédito liberado.

**Acceptance Scenarios**:

1. **Given** o dono escolhe boleto, **When** confirma, **Then** o painel mostra a linha digitável, o link
   do PDF e o vencimento (3 dias corridos), e a compra fica "Aguardando pagamento".
2. **Given** um boleto vencido sem pagamento, **When** passa o prazo de tolerância do provedor, **Then** a
   compra passa a "Expirada" e nada é creditado.
3. **Given** um boleto pago, **When** o provedor confirma, **Then** o crédito é liberado e o email é
   enviado.

---

### User Story 4 - Assinar o plano com cobrança recorrente (Priority: P1)

Ao fazer upgrade ou trocar o ciclo para um plano pago, o dono cria uma assinatura com PIX, boleto ou
cartão de crédito. O plano muda só depois do primeiro pagamento confirmado. Depois disso, a cobrança se
renova sozinha a cada mês ou ano:
- no cartão, o valor é cobrado automaticamente;
- no PIX e no boleto, o sistema gera a cobrança do período, e o dono recebe um email com o link para
  pagar.

**Why this priority**: os planos são a maior parte da receita, e a renovação automática evita que o
agente perca o plano por esquecimento.

**Independent Test**: no ambiente de testes, assinar o Business mensal com cartão, ver o plano mudar na
hora, simular a cobrança do mês seguinte e ver a renovação registrada no histórico.

**Acceptance Scenarios**:

1. **Given** um agente no Basic, **When** o dono escolhe Business mensal e cartão de crédito aprovado,
   **Then** o plano muda na hora, a assinatura fica ativa com a próxima cobrança em um mês e a compra
   aparece como "Paga".
2. **Given** a mesma escolha com PIX, **When** o dono confirma, **Then** o plano continua Basic até o
   pagamento, e a primeira cobrança aparece como "Aguardando pagamento" com R$ 990,00.
3. **Given** uma assinatura ativa, **When** chega a data de renovação e o pagamento é confirmado, **Then**
   o período e a cota do mês são renovados, a renovação entra no histórico e o dono recebe o email.
4. **Given** uma renovação não paga, **When** passam 7 dias do vencimento, **Then** o agente volta para o
   Gratuito, com as configurações guardadas, a assinatura é cancelada e o dono é avisado por email. Antes
   disso, ele recebe um aviso no vencimento e outro 3 dias depois.
5. **Given** uma assinatura ativa, **When** o dono faz upgrade, **Then** a assinatura atual é cancelada e
   uma nova começa com o plano novo, cobrando o valor cheio do novo período, sem proporcional.
6. **Given** uma assinatura ativa, **When** o dono faz downgrade para outro plano pago, **Then** o plano
   continua até o fim do período já pago, e a renovação seguinte cobra o valor do plano menor.
7. **Given** uma assinatura ativa, **When** o dono cancela ou troca para o Gratuito, **Then** nada é
   cobrado de novo, e o plano pago continua até o fim do período já pago.
8. **Given** uma cobrança pendente de upgrade, **When** o dono pede outra troca de plano, **Then** o
   painel avisa que existe um pagamento pendente e oferece cancelá-lo antes.

---

### User Story 5 - Acompanhar pagamentos e a assinatura (Priority: P3)

No histórico de compras, o dono vê a situação de cada pagamento: Aguardando pagamento, Paga, Recusada,
Expirada, Cancelada, Estornada e, para as compras antigas, Sem cobrança. Num pagamento pendente, ele pode
reabrir o PIX ou o boleto, ou cancelar. Na página de plano, ele vê a assinatura: forma de pagamento,
próxima cobrança, valor, e os botões para trocar o cartão e cancelar.

**Why this priority**: dá autonomia, mas o fluxo principal funciona sem isso.

**Independent Test**: gerar um PIX, sair da tela, reabrir pelo histórico e cancelar.

**Acceptance Scenarios**:

1. **Given** um PIX pendente, **When** o dono clica em "Ver PIX" no histórico, **Then** o QR Code e o
   código aparecem de novo.
2. **Given** um pagamento pendente, **When** o dono cancela, **Then** a cobrança é cancelada no provedor e
   a compra passa a "Cancelada".
3. **Given** uma assinatura no cartão, **When** o dono troca o cartão, **Then** as próximas cobranças usam
   o cartão novo, e o cartão antigo não fica guardado em nenhum lugar do AvaBot.

---

### Edge Cases

- **Confirmação que não chega**: a página de pagamento consulta a situação periodicamente, e uma rotina
  de conciliação consulta o provedor para as cobranças pendentes.
- **Confirmação de um pagamento desconhecido ou de outro ambiente**: é ignorada e registrada sem dados
  sensíveis.
- **Aviso de pagamento falsificado**: avisos sem a credencial do provedor são recusados e nada é
  creditado.
- **Estorno ou chargeback depois do crédito**: a compra passa a "Estornada". Os tokens ainda não usados
  são retirados do saldo avulso (sem ficar negativo). Um plano estornado volta para o plano anterior no
  fim do período, e o dono é avisado por email.
- **Pagamento em valor diferente do cobrado**: não credita, e a compra fica para revisão manual.
- **Provedor fora do ar**: a cobrança não é criada, o painel mostra "Não foi possível iniciar o pagamento.
  Tente de novo em instantes." e nada é gravado como pago.
- **Valor abaixo do mínimo do provedor**: cobranças abaixo de R$ 5,00 são recusadas. Um pacote abaixo do
  mínimo aparece indisponível, com o motivo.
- **Cartão da assinatura recusado na renovação**: segue a regra da renovação não paga: avisos, e o
  Gratuito depois de 7 dias.
- **Quem pode pagar**: só o dono do agente. Membros veem o histórico e as situações, sem botão de pagar.
- **Duplo clique ou duas abas**: a mesma compra não gera duas cobranças. Um pedido repetido devolve a
  cobrança pendente existente.
- **Compras antigas (feature 031)**: continuam "Sem cobrança" e nunca são cobradas.

## Requirements *(mandatory)*

### Functional Requirements

**Cobrança**

- **FR-001**: O sistema MUST permitir pagar a compra de tokens e a assinatura de plano (upgrade ou troca
  de ciclo para um plano pago) com PIX, boleto e cartão de crédito. O cartão de débito fica fora desta
  feature.
- **FR-002**: O plano ou os tokens MUST ser liberados só depois da confirmação do pagamento pelo provedor.
  No cartão de crédito aprovado, a liberação é imediata.
- **FR-003**: O pagamento com cartão MUST acontecer inteiramente no painel do AvaBot, sem redirecionar
  para uma página do provedor nem abri-la em nova aba ou em quadro embutido.
- **FR-004**: Cada compra MUST gerar no máximo uma cobrança ativa. Repetir o pedido devolve a cobrança
  pendente existente.
- **FR-005**: Os planos pagos MUST ser cobrados por assinatura recorrente, mensal ou anual conforme o
  ciclo. Upgrade: cancela a assinatura atual e cria outra, com o valor cheio do novo período e sem
  proporcional. Downgrade para outro plano pago: vale na próxima renovação. Cancelamento ou troca para o
  Gratuito: nenhuma cobrança nova, e o plano pago continua até o fim do período pago.
- **FR-005a**: Cada renovação paga MUST renovar o período e a cota do mês e entrar no histórico como uma
  compra do tipo "Renovação".
- **FR-005b**: Uma renovação não paga MUST gerar avisos por email no vencimento e 3 dias depois. Com 7
  dias de atraso, o agente volta para o Gratuito, com as configurações guardadas, e a assinatura é
  cancelada.
- **FR-006**: O preço do pacote de tokens MUST ser US$ 0,90 por milhão de tokens (custo de US$ 6,00 por
  20 milhões, vezes 3), convertido para reais pela cotação fixa da configuração (padrão R$ 5,50) e
  arredondado para o centavo. O preço em reais MUST aparecer antes da escolha do pacote. Pacotes abaixo
  do mínimo do provedor (R$ 5,00) aparecem indisponíveis.
- **FR-007**: O preço dos planos MUST continuar o do catálogo atual: mensal, ou anual com o desconto do
  plano.

**Dados sensíveis**

- **FR-008**: O sistema MUST NOT gravar em banco, arquivo, cache, fila ou log o número do cartão, o código
  de segurança ou a validade. O mesmo vale para a chave de acesso ao provedor e para o segredo dos avisos.
- **FR-009**: O histórico MAY mostrar apenas a bandeira e os 4 últimos dígitos do cartão.
- **FR-010**: Os dados do cartão MUST trafegar só por conexão segura, do formulário direto para o
  processamento do pagamento. Eles não ficam guardados para compras futuras.
- **FR-011**: Os logs de pagamento MUST registrar só identificadores (compra, cobrança, agente), situação
  e valor. Documentos (CPF/CNPJ) aparecem mascarados, e nunca aparecem dados do cartão.
- **FR-012**: Mensagens de erro ao usuário MUST NOT repetir os dados do cartão.

**Confirmação**

- **FR-013**: O sistema MUST receber os avisos de pagamento do provedor, aceitar só avisos autenticados
  com a credencial combinada e processar cada aviso uma única vez.
- **FR-014**: O sistema MUST conciliar periodicamente as cobranças pendentes com o provedor, para o caso
  de um aviso perdido.
- **FR-015**: A situação da compra MUST seguir: Aguardando pagamento → Paga, Recusada, Expirada ou
  Cancelada; e Paga → Estornada.
- **FR-016**: O email de troca de plano e o de compra de tokens (feature 031) MUST sair só na
  confirmação, com o texto "Pagamento confirmado" no lugar de "Nenhuma cobrança foi feita".

**Tela**

- **FR-017**: O painel MUST mostrar, para PIX, o QR Code, o código copia e cola, o valor e a validade.
  Para boleto, a linha digitável, o link do PDF e o vencimento. Para cartão, um formulário com validação
  dos campos.
- **FR-018**: A tela de pagamento pendente MUST atualizar sozinha quando o pagamento for confirmado.
- **FR-019**: O histórico de compras MUST mostrar a situação real do pagamento e a forma de pagamento.
  Nos pendentes, MUST permitir reabrir o PIX ou o boleto e cancelar.
- **FR-020**: Só o dono do agente MUST poder iniciar ou cancelar um pagamento ou uma assinatura e trocar
  o cartão da assinatura.

**Ambiente**

- **FR-021**: O ambiente de homologação MUST usar o ambiente de testes do provedor, e produção o ambiente
  real. Uma credencial de um ambiente MUST ser recusada no outro.

### Key Entities

- **Compra** (existente, feature 031): ganha a forma de pagamento, a situação do pagamento, a data da
  confirmação, o identificador da cobrança no provedor e, no cartão, a bandeira e os 4 últimos dígitos.
- **Assinatura**: a cobrança recorrente do plano de um agente no provedor: plano, ciclo, valor, forma de
  pagamento, próxima cobrança, situação (ativa, em atraso, cancelada) e, no cartão, a bandeira e os 4
  últimos dígitos. No máximo uma ativa por agente.
- **Cobrança**: o pedido de pagamento no provedor, ligado a uma compra. Guarda o valor, a forma, o
  vencimento, os dados de exibição do PIX ou do boleto e a situação.
- **Cliente de pagamento**: o cadastro do dono no provedor (nome, email, CPF ou CNPJ). Criado uma vez por
  usuário e reaproveitado.
- **Aviso de pagamento**: cada aviso recebido do provedor, com identificador e tipo, para garantir que
  seja processado uma única vez. Não guarda dados de cartão.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um dono consegue comprar tokens com PIX em menos de 2 minutos, da escolha do pacote até a
  confirmação na tela.
- **SC-002**: 100% dos pagamentos confirmados liberam o crédito exatamente uma vez, mesmo com avisos
  repetidos.
- **SC-003**: 0 ocorrências de número de cartão, código de segurança ou validade no banco, nos logs ou nas
  respostas da API, verificadas por busca nos dados depois de um ciclo de testes com cartão.
- **SC-004**: 0 redirecionamentos para páginas do provedor nos pagamentos com cartão.
- **SC-005**: Um pagamento confirmado aparece como "Paga" na tela em até 10 segundos depois do aviso do
  provedor.
- **SC-006**: Um aviso perdido é recuperado pela conciliação em até 30 minutos.
- **SC-007**: Nenhum plano pago é liberado e nenhum token é creditado sem pagamento confirmado.
- **SC-008**: 100% das renovações pagas renovam o período, e 100% das renovações com 7 dias de atraso
  levam o agente ao Gratuito.

## Assumptions

- **Provedor**: o Asaas, pela skill `dotnet-asaas`, com o ambiente de testes em homologação e o ambiente
  real em produção. A chave de acesso e o segredo dos avisos ficam só em secrets do cluster.
- **Cartão**: os dados vão do formulário do painel para a API do AvaBot, que os repassa ao provedor na
  mesma requisição, sem guardar. Não há cartão salvo para compras futuras.
- **Parcelamento**: não há; o cartão de crédito é cobrado à vista.
- **Cartão da assinatura**: o provedor guarda o cartão (por um token próprio) para as renovações. O
  AvaBot guarda só o token do provedor, a bandeira e os 4 últimos dígitos, nunca os dados do cartão.
- **Débito**: fica para uma feature futura, quando houver um meio de cobrar débito sem redirecionar.
- **CPF ou CNPJ**: o provedor exige o documento do pagador. Ele é pedido no primeiro pagamento, guardado no
  cadastro do usuário e mostrado mascarado.
- **Validade**: o PIX vale 24 horas e o boleto vence em 3 dias corridos. Na assinatura, a cobrança de PIX
  ou boleto de cada período é gerada 5 dias antes do vencimento.
- **Cotação**: fica na configuração do ambiente e só muda por deploy. O preço de cada compra é gravado
  no momento da compra.
- **Pacotes**: continuam os atuais, de 1, 5 e 10 milhões de tokens.
- **Nota fiscal**: fora do escopo.
- **Reembolso pelo painel**: fora do escopo. O estorno é feito no painel do provedor, e o sistema só reage
  ao aviso.
- **Compras antigas**: continuam "Sem cobrança". Os agentes que já estão num plano pago sem assinatura
  (troca feita antes desta feature) mantêm o plano até a data de renovação atual; nessa data, o dono é
  convidado a assinar e, sem assinatura, o agente volta para o Gratuito.
