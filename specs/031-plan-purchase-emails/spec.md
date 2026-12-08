# Feature Specification: Emails e histórico de compras de planos e tokens

**Feature Branch**: `031-plan-purchase-emails`
**Created**: 2026-12-08
**Status**: Draft
**Input**: User description: "Deve enviar mensagens por email sempre q o usuário mudar um plano, fazer upgrade ou downgrade. Enviar mensagens tb sempre que o usuário comprar mais tokens. Deve guardar um histórico dessas compras e estar disponível tem tela. Por enquanto não deve efetuar cobranças, isso será implementado posteriormente"

## Contexto

Hoje, desde a feature 028:
- o dono troca o plano do agente (Gratuito, Basic, Pro, Business, Business + BI e Max; mensal ou anual)
  e compra pacotes de tokens avulsos (1, 5 ou 10 milhões);
- as duas ações valem na hora, sem cobrança;
- a página de plano já mostra o histórico de trocas de plano, sem valores;
- o cartão de tokens avulsos lista os pacotes comprados, também sem valores;
- nenhum email é enviado nessas ações;
- os emails transacionais existem desde a feature 025 (boas-vindas, convites, senha, suspensão).

Esta feature:
- avisa por email cada troca de plano e cada compra de tokens;
- guarda o valor de cada compra, como ele era no momento;
- reúne tudo num histórico de compras na tela.

A cobrança continua desligada e virá numa feature futura.

## Clarifications

### Session 2026-12-08

- Q: Quem recebe os emails? → A: só o dono do agente.
- Q: Preço dos pacotes de tokens? → A: sem valor por enquanto ("—"); o preço vem com a cobrança.
- Q: Onde fica o histórico? → A: nos dois lugares, por agente (página de plano) e na conta (página nova),
  mas cada compra é ligada ao agente, não à conta.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Email ao trocar de plano (Priority: P1)

Quando o dono troca o plano de um agente, recebe um email que diz se foi upgrade ou downgrade. O email
traz:
- o plano anterior e o novo, com o ciclo (mensal ou anual);
- o valor do novo plano;
- os recursos ganhos ou perdidos;
- a data;
- o aviso de que nenhuma cobrança foi feita.

**Why this priority**: troca de plano mexe no que o agente pode fazer. O email é o comprovante e alerta
caso alguém da equipe tenha feito a troca sem o dono saber.

**Independent Test**: trocar um agente de Basic para Business e receber o email "upgrade"; voltar para
Basic e receber o email "downgrade".

**Acceptance Scenarios**:

1. **Given** um agente no Basic, **When** o dono troca para Business, **Then** o dono recebe um email de
   upgrade com Basic → Business, o valor mensal do Business, os recursos ganhos (WhatsApp, MCP, mais
   tokens) e a nota "Nenhuma cobrança foi feita".
2. **Given** um agente no Business, **When** o dono troca para Basic, **Then** o email é de downgrade e
   lista os recursos perdidos.
3. **Given** um agente no Pro mensal, **When** o dono troca para Pro anual, **Then** o email é de troca
   de ciclo, com o valor anual e o desconto.
4. **Given** um agente novo criado no Gratuito, **When** ele é criado, **Then** nenhum email de troca de
   plano sai; o email de boas-vindas existente continua igual.
5. **Given** que o envio do email falha, **When** a troca é feita, **Then** a troca vale do mesmo jeito,
   e a falha fica registrada para diagnóstico.

---

### User Story 2 - Email ao comprar tokens (Priority: P1)

Quando o dono compra um pacote de tokens avulsos, recebe um email com:
- o agente;
- a quantidade de tokens;
- o saldo avulso depois da compra;
- a data;
- o aviso de que nenhuma cobrança foi feita.

**Why this priority**: faz parte do pedido e é o comprovante da compra.

**Independent Test**: comprar 5 milhões de tokens e receber o email com a quantidade e o novo saldo.

**Acceptance Scenarios**:

1. **Given** um agente com saldo avulso de 1 milhão, **When** o dono compra 5 milhões, **Then** recebe
   um email com "5.000.000 tokens", o saldo avulso de 6 milhões e a nota de que não houve cobrança, sem
   valor (Q2 = B).
2. **Given** duas compras seguidas, **When** elas terminam, **Then** saem dois emails, um por compra.

---

### User Story 3 - Histórico de compras na tela (Priority: P2)

O dono e os membros veem, na página de plano, todas as compras do agente: trocas de plano e pacotes de tokens, da
mais recente para a mais antiga. Cada linha mostra:
- a data;
- o tipo (Upgrade, Downgrade, Troca de ciclo, Tokens avulsos);
- a descrição (ex.: "Basic → Business, mensal" ou "5.000.000 tokens");
- o valor;
- quem fez;
- a situação do pagamento ("Sem cobrança" nesta fase).

**Why this priority**: o histórico já existe em partes. Consolidá-lo, com valores, prepara a cobrança
futura, mas os emails entregam valor antes.

**Independent Test**: depois de uma troca de plano e de uma compra de tokens, abrir o histórico de
compras e ver as duas linhas com valores.

**Acceptance Scenarios**:

1. **Given** um agente com 2 trocas de plano e 1 compra de tokens, **When** o dono abre o histórico de
   compras, **Then** vê 3 linhas na ordem certa, com valor ("—" nos tokens), autor e "Sem cobrança".
2. **Given** um plano cujo preço mudou depois da compra, **When** o histórico é aberto, **Then** a linha
   antiga mostra o valor da época, não o atual.
3. **Given** um agente com mais de 20 compras, **When** o histórico é aberto, **Then** ele é paginado.
4. **Given** um membro não dono, **When** abre o histórico, **Then** vê as mesmas linhas, só para
   leitura.
5. **Given** um usuário membro de 3 agentes, **When** abre o histórico de compras da conta, **Then** vê as
   compras dos 3 agentes juntas, com o nome do agente em cada linha, e pode filtrar por agente.
6. **Given** trocas de plano feitas antes desta feature, **When** o histórico é aberto, **Then** elas
   aparecem com o tipo e a descrição, e o valor aparece como "—", porque não foi guardado na época.

### Edge Cases

- **Troca para o mesmo plano e ciclo**: não acontece troca, não sai email e não entra no histórico.
- **Dono sem email válido**: a troca vale, o email não sai, e a falha fica registrada.
- **Troca feita por quem não é o dono**: hoje só o dono troca. Se isso mudar, o email vai para o dono
  (ver FR-003).
- **Downgrade que desliga recursos**: o email lista o que deixou de funcionar (Telegram, WhatsApp, Power
  BI, MCP, imagem e nome personalizados) e explica que as configurações continuam guardadas.
- **Plano retirado do catálogo**: a linha do histórico mantém o nome e o valor da época.
- **Plano Gratuito**: as trocas de/para o Gratuito entram no histórico com valor 0.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Cada troca de plano feita pelo dono MUST gerar um email classificado como **upgrade** (plano
  de ordem maior), **downgrade** (plano de ordem menor) ou **troca de ciclo** (mesmo plano, outro ciclo).
- **FR-002**: Cada compra de pacote de tokens MUST gerar um email de compra de tokens.
- **FR-003**: Os emails MUST ir só para o dono do agente (Q1 = A).
- **FR-004**: O email de troca de plano MUST trazer:
  - o agente, o plano anterior e o novo, e o ciclo;
  - o valor do novo plano (mensal, ou anual com o desconto);
  - os recursos ganhos ou perdidos;
  - a data e quem fez a troca;
  - um link para a página de plano;
  - a nota de que nenhuma cobrança foi feita.
- **FR-005**: O email de compra de tokens MUST trazer:
  - o agente e a quantidade, sem valor nesta fase (FR-008);
  - o saldo avulso depois da compra;
  - a data e quem comprou;
  - um link para a página de plano;
  - a nota de que nenhuma cobrança foi feita.
- **FR-006**: Uma falha no envio do email MUST NOT desfazer nem bloquear a troca de plano ou a compra; a
  falha fica registrada.
- **FR-007**: O sistema MUST guardar, em cada troca de plano e compra de tokens:
  - o tipo e a descrição;
  - o valor no momento, em reais;
  - quem fez e quando;
  - a situação do pagamento: "Sem cobrança" nesta fase, pronta para receber outras situações quando a
    cobrança existir.
- **FR-008**: Os pacotes de tokens não têm preço nesta fase (Q2 = B). O email e o histórico mostram a
  quantidade e o valor como "—". O registro fica pronto para receber o valor quando a cobrança existir.
- **FR-009**: O histórico de compras MUST ficar disponível em dois lugares (Q3 = C):
  - **Por agente**, na página de plano, no lugar do histórico atual de trocas de plano.
  - **Na conta**, numa página nova com as compras de todos os agentes de que o usuário é membro, com o nome
    do agente em cada linha e filtro por agente.
  - Cada compra pertence ao **agente**, não à conta. A visão da conta só junta as compras dos agentes que
    a pessoa acessa hoje; se ela deixar de ser membro, as compras daquele agente somem da visão dela e
    continuam no agente.
- **FR-010**: O histórico MUST listar trocas de plano e compras de tokens juntas, da mais recente para a
  mais antiga, paginadas de 20 em 20. Cada linha traz data, tipo, descrição, valor, autor e situação do
  pagamento.
- **FR-011**: As trocas de plano anteriores a esta feature MUST aparecer no histórico com o valor "—". A
  criação do agente e a migração inicial não são compras e não aparecem.
- **FR-012**: Nenhuma cobrança MUST ser feita. A tela e os emails deixam isso claro ("Sem cobrança").
- **FR-013**: Só membros do agente veem o histórico dele.

### Key Entities

- **Compra**: registro de uma troca de plano ou compra de tokens, ligado ao **agente** (não à conta). Guarda o agente, o tipo (upgrade,
  downgrade, troca de ciclo, tokens), a descrição, o plano de origem e o de destino, o ciclo, a
  quantidade de tokens, o valor em reais na época, quem fez, quando e a situação do pagamento.
- **Email de plano / Email de tokens**: dois modelos novos de email transacional.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das trocas de plano e compras de tokens geram um email ao destinatário definido,
  entregue em até 2 minutos quando o serviço de email está no ar.
- **SC-002**: 100% das trocas de plano e compras de tokens feitas depois desta feature aparecem no
  histórico com valor, autor e data.
- **SC-003**: O dono encontra uma compra específica no histórico em menos de 30 segundos.
- **SC-004**: Nenhuma troca ou compra falha por causa do envio de email.
- **SC-005**: Nenhuma cobrança é feita.

## Assumptions

- Os emails usam o mesmo serviço, a mesma moldura visual e o mesmo idioma (pt-BR) dos emails da feature
  025.
- A ordem do plano (Gratuito < Basic < Pro < Business < Business + BI < Max) define o que é upgrade e o
  que é downgrade.
- O valor guardado de um plano é o preço do ciclo escolhido no momento: mensal, ou total anual com o
  desconto.
- A situação "Sem cobrança" é a única nesta fase. Valores como "Pago" e "Pendente" ficam para a feature
  de cobrança.
- A troca de plano e a compra de tokens continuam valendo na hora, como hoje.
- A criação de um agente não é compra e não gera email de plano.
