# Feature Specification: Ambiente de homologação (Homolog)

**Feature Branch**: `024-homolog-environment`
**Created**: 2026-12-06
**Status**: Draft
**Input**: User description: "crie o ambiente Homolog com a skill dotnet-env, esse ambiente irá subir para o k8s em outros pods usando uma url https://homolog.avabot.net"

## Contexto

Hoje o AvaBot tem três ambientes: Development (máquina local), Docker (compose local) e Production
(cluster Kubernetes, em `https://avabot.net`). Não há onde validar uma versão com banco de dados e
acesso real pela internet antes de ela ir para produção. A feature 023, por exemplo, foi para o
branch `env/homolog` mas não pôde ser testada de ponta a ponta.

Esta feature cria um quarto ambiente, **Homolog**. Ele roda no mesmo cluster de produção, mas em
pods separados e com dados separados, e atende em `https://homolog.avabot.net`.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Publicar uma versão em homologação (Priority: P1)

Quem desenvolve envia uma versão para o branch `env/homolog`. Ela é publicada em
`https://homolog.avabot.net`, sem nenhum efeito sobre `https://avabot.net`. Depois a pessoa abre o
endereço e testa o painel, o chat, o widget e o MCP com a versão nova.

**Why this priority**: é o motivo de existir o ambiente. Sem a publicação, nada mais da feature tem
valor.

**Independent Test**: fazer merge de uma mudança visível no `env/homolog`, esperar a publicação e
conferir que a mudança aparece em `https://homolog.avabot.net` e não aparece em
`https://avabot.net`.

**Acceptance Scenarios**:

1. **Given** uma mudança mergeada no `env/homolog`, **When** a publicação de homologação termina,
   **Then** `https://homolog.avabot.net` serve a versão nova, e a página de saúde da API responde
   que está saudável.
2. **Given** a publicação de homologação em andamento ou com falha, **When** alguém usa
   `https://avabot.net`, **Then** produção continua respondendo, com a mesma versão de antes.
3. **Given** uma versão com testes unitários falhando, **When** ela chega ao `env/homolog`, **Then**
   a publicação para antes de trocar a versão em homologação, que continua com a versão anterior.
4. **Given** quem desenvolve quer homologar um branch que ainda não foi mergeado, **When** dispara
   a publicação de homologação à mão, escolhendo o branch, **Then** esse branch é publicado em
   homologação.

---

### User Story 2 - Dados de homologação isolados de produção (Priority: P1)

Tudo o que se faz em homologação fica separado de produção: contas, agentes, documentos, conversas,
convites, chaves MCP e consultas. Homologação também não lê nada de produção.

**Why this priority**: misturar dados pode corromper ou expor dados reais de clientes. É um
requisito de segurança, tão crítico quanto a publicação.

**Independent Test**: criar uma conta e um agente em homologação e conferir que não aparecem em
produção. Conferir também que uma conta de produção não consegue entrar em homologação, a menos que
seja cadastrada lá.

**Acceptance Scenarios**:

1. **Given** um agente criado em homologação, **When** alguém lista os agentes em produção,
   **Then** ele não aparece.
2. **Given** um login válido em produção, **When** o mesmo token é usado na API de homologação,
   **Then** ele é recusado como não autenticado. O contrário também vale.
3. **Given** a publicação de homologação, **When** ela aplica mudanças de estrutura no banco,
   **Then** só o banco de homologação muda.
4. **Given** uma chave MCP criada em homologação, **When** ela é usada contra produção, **Then** é
   recusada. O contrário também vale.

---

### User Story 3 - Configuração do ambiente Homolog no projeto (Priority: P2)

O projeto ganha a configuração do ambiente Homolog, no mesmo padrão dos outros três. Quem roda a
API sabe, pelo nome do ambiente, que configuração vale. Os segredos de homologação ficam fora do
repositório, do mesmo jeito que os de produção.

**Why this priority**: sustenta a P1, mas pode ser entregue e conferido sozinho (a API sobe como
Homolog localmente com a configuração certa).

**Independent Test**: subir a API localmente com o ambiente Homolog e conferir que ela carrega as
configurações de homologação e reclama, de forma clara, dos segredos que faltam.

**Acceptance Scenarios**:

1. **Given** a API iniciada como Homolog, **When** ela sobe, **Then** usa as configurações próprias
   de homologação e registra no log que o ambiente é Homolog.
2. **Given** um segredo obrigatório de homologação ausente, **When** a publicação roda, **Then** ela
   falha cedo, com uma mensagem que diz qual segredo falta, antes de mexer nos pods.
3. **Given** o repositório, **When** alguém procura credenciais de homologação, **Then** não há
   nenhuma versionada. Só há exemplos com valores fictícios.

---

### User Story 4 - Operar o ambiente de homologação (Priority: P3)

Quem cuida da infraestrutura consegue ver os logs, a situação e a versão em homologação, e
reiniciar ou voltar a versão anterior, sem tocar em produção.

**Why this priority**: necessário no dia a dia, mas o ambiente já gera valor sem isso, via a
publicação normal.

**Independent Test**: com a credencial de homologação, listar os pods e ler os logs da API de
homologação. Com a mesma credencial, tentar ler os pods de produção e receber recusa.

**Acceptance Scenarios**:

1. **Given** a credencial da publicação de homologação, **When** ela é usada contra os recursos de
   produção, **Then** o acesso é negado.
2. **Given** uma versão ruim em homologação, **When** se publica de novo uma versão anterior,
   **Then** homologação volta a ela.

---

### Edge Cases

- **Publicação de produção e de homologação ao mesmo tempo**: uma não pode interferir na outra
  (recursos, imagens, segredos e credenciais diferentes).
- **Widget embutido**: o widget servido por homologação aponta para a API de homologação, e não
  para a de produção.
- **Links gerados pela aplicação** (convites, endereço do MCP, webhook do Telegram): em homologação
  usam `https://homolog.avabot.net`.
- **Telegram**: um bot configurado num agente de homologação registra o webhook em homologação. Se
  o mesmo bot também estiver em produção, o último registro vence. Isso fica documentado como
  cuidado: em homologação, use bots de teste.
- **Indexação por buscadores**: homologação não deve ser indexada nem confundida com o site
  oficial.
- **Falta de capacidade no cluster**: se não houver memória para os pods de homologação, eles
  ficam pendentes, e produção não é afetada.
- **Primeiro acesso**: o banco de homologação começa vazio. A primeira conta é criada pelo cadastro
  aberto, ou pela conta de administrador configurada nos segredos de homologação.
- **WhatsApp**: assim como em produção, não roda em homologação. As telas de WhatsApp mostram erro
  de conexão.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O projeto MUST ter um quarto ambiente de execução, **Homolog**, com configuração
  própria, ao lado de Development, Docker e Production. O padrão de configuração por ambiente é o
  mesmo.
- **FR-002**: O ambiente Homolog MUST atender em `https://homolog.avabot.net`. Isso vale para o
  painel, a API (`/api`), o chat em tempo real, o MCP e o widget, com HTTPS público como em
  produção.
- **FR-003**: Homolog MUST rodar no mesmo cluster Kubernetes de produção, mas com pods, serviços,
  regras de entrada, configurações e segredos próprios, num espaço isolado do de produção.
- **FR-004**: Homolog MUST usar um banco de dados próprio. Nenhuma leitura ou escrita pode ir ao
  banco de produção.
- **FR-005**: Homolog MUST usar segredos próprios. Em especial, a chave de assinatura dos logins
  MUST ser diferente da de produção, para que tokens e chaves de um ambiente não valham no outro.
- **FR-006**: Cada atualização do branch `env/homolog` MUST publicar automaticamente essa versão
  em homologação.
- **FR-007**: A publicação de homologação MUST também poder ser disparada à mão, para qualquer
  branch ou tag, inclusive para voltar a uma versão anterior.
- **FR-008**: A publicação de homologação MUST rodar os testes unitários e o build do frontend
  antes de trocar a versão. Se algo falhar, homologação fica como estava.
- **FR-009**: A publicação de homologação MUST NOT alterar nada de produção: pods, configurações,
  segredos, imagens em uso ou banco.
- **FR-010**: A credencial usada pela publicação de homologação MUST ter permissão só sobre os
  recursos de homologação.
- **FR-011**: Nenhuma credencial de homologação MUST ficar no repositório. Os segredos ficam no
  cofre do GitHub, separados dos de produção, e o repositório traz só exemplos com valores
  fictícios.
- **FR-012**: O frontend e o widget servidos em homologação MUST chamar a API de homologação, e
  links gerados pela aplicação MUST usar o endereço de homologação.
- **FR-013**: Homologação MUST mostrar, de forma visível no painel, que o ambiente não é produção.
- **FR-014**: Homologação MUST pedir aos buscadores para não indexar o site.
- **FR-015**: A publicação de homologação MUST NOT criar tag, versão nem release no GitHub. Isso
  continua acontecendo só pela `main`.
- **FR-016**: A documentação de implantação MUST descrever o ambiente Homolog:
  - a preparação inicial, feita uma vez pelo administrador do cluster (espaço isolado, credencial
    restrita, banco, DNS, segredos);
  - como publicar e como voltar uma versão;
  - os cuidados com Telegram e WhatsApp.
- **FR-017**: Produção MUST continuar funcionando exatamente como hoje. A publicação de produção
  continua manual, e os endereços e configurações de produção não mudam.

### Key Entities

- **Ambiente Homolog**:
  - configuração própria e endereço `https://homolog.avabot.net`;
  - espaço isolado no cluster, banco próprio e segredos próprios;
  - recebe versões do branch `env/homolog`.
- **Publicação de homologação**: o processo que testa, empacota e publica uma versão em
  homologação, guardando qual versão está no ar.
- **Credencial de publicação de homologação**: dá acesso só ao espaço de homologação do cluster.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Uma versão mergeada no `env/homolog` fica disponível em `https://homolog.avabot.net`
  em até 15 minutos, sem nenhuma ação manual.
- **SC-002**: Em 100% das publicações de homologação, produção não muda: a versão no ar, o número
  de reinícios dos pods e os dados permanecem os mesmos.
- **SC-003**: Nenhum dado criado em homologação aparece em produção, e vice-versa. Isso é conferido
  com uma conta, um agente e um convite criados em cada ambiente.
- **SC-004**: Um login ou chave MCP de um ambiente é recusado no outro em 100% das tentativas.
- **SC-005**: O roteiro de validação da feature 023 (membros, convites, suspensão) pode ser
  executado inteiro em homologação.
- **SC-006**: Quem abre o painel de homologação identifica, sem ler documentação, que não está em
  produção.

## Assumptions

- **Gatilho**: o nome `env/homolog` indica um branch de ambiente, então publicar a cada atualização
  dele é o comportamento esperado. Produção continua só manual.
- **Banco**: é um banco novo e vazio, no mesmo servidor PostgreSQL externo de produção (mesmo
  firewall já liberado para o cluster) ou em outro, à escolha do administrador. **Não** há cópia de
  dados de produção, para não expor dados reais de clientes. Se um dia for preciso dado parecido
  com o real, isso será outra feature, com anonimização.
- **DNS e HTTPS**: `homolog.avabot.net` passa pela mesma Cloudflare e pelo mesmo túnel
  compartilhado já usados por `avabot.net`. O administrador cria o registro e a rota do túnel na
  preparação inicial.
- **Capacidade**: o cluster tem folga para uma réplica de API e uma de frontend a mais, com os
  mesmos limites de produção.
- **Integrações externas**: em homologação, chave da OpenAI, Power BI e Telegram são configurados
  por agente ou por segredo do ambiente, preferencialmente com credenciais de teste. A chave de
  cifragem dos segredos do Power BI de homologação é própria, porque o banco começa vazio.
- **WhatsApp**: fica fora, como em produção.
- **Ambiente Docker local**: continua como está. Homolog não roda no compose local.

## Out of Scope

- Copiar ou sincronizar dados de produção para homologação.
- Ambientes efêmeros por pull request.
- Promover automaticamente de homologação para produção.
- Ligar o WhatsApp em homologação.
