# Feature Specification: Backend na pasta `backend/`

**Feature Branch**: `022-backend-folder-layout`
**Created**: 2026-12-06
**Status**: Draft
**Input**: User description: "a mudança dos projetos .NET para backend/"

## Contexto

A constitution v2.0.0 (Princípio III — Estrutura do Repositório) exige que cada componente fique na
sua pasta: backend em `backend/` e frontend em `frontend/`, com a raiz reservada a arquivos de
repositório, documentação e infraestrutura. Hoje a solução .NET e seus projetos estão na raiz,
misturados com o frontend, a documentação e a infraestrutura. A constitution registrou isso como
`TODO(layout-backend)`. Esta feature fecha esse TODO.

É uma reorganização de pastas: nenhum comportamento da aplicação muda para quem usa o AvaBot
(painel, chat, widget, Telegram, Power BI, MCP).

## User Scenarios & Testing *(mandatory)*

Os "usuários" desta feature são as pessoas e os agentes que mantêm o AvaBot (desenvolvedores,
`dotnet-developer`, `qa-developer`, `devops-engineer`, `analyst`) e a própria pipeline de deploy.

### User Story 1 - Backend organizado em `backend/` sem quebrar o build local (Priority: P1)

Quem desenvolve abre o repositório e encontra todo o código do backend em `backend/`: a solução,
os projetos da API, das camadas, do console, da calibração e dos testes. Compila e roda os testes
unitários a partir dessa pasta, como fazia antes na raiz.

**Why this priority**: é o objetivo da feature e a base para as demais histórias; sem o build local
funcionando nada mais pode ser validado.

**Independent Test**: num clone limpo, compilar a solução e rodar os testes unitários a partir de
`backend/`; o resultado (compilação e quantidade de testes aprovados) deve ser igual ao de antes da
mudança.

**Acceptance Scenarios**:

1. **Given** o repositório após a mudança, **When** alguém lista a raiz, **Then** não há mais
   solução nem projetos .NET na raiz; todos estão em `backend/`.
2. **Given** um clone limpo, **When** alguém compila a solução em `backend/`, **Then** a compilação
   termina sem erros e sem avisos novos.
3. **Given** um clone limpo, **When** alguém roda os testes unitários em `backend/`, **Then** passam
   os mesmos testes que passavam antes da mudança.
4. **Given** o histórico do git, **When** alguém consulta o histórico de um arquivo movido, **Then**
   o histórico anterior à mudança continua acessível (o arquivo aparece como movido, não como
   apagado e recriado).

---

### User Story 2 - Imagem e deploy continuam funcionando (Priority: P1)

O `devops-engineer` dispara o deploy de produção manualmente, como hoje. A pipeline roda os testes,
gera a imagem da API a partir de `backend/`, gera a imagem do frontend e publica no cluster. A API
sobe e responde como antes.

**Why this priority**: um deploy quebrado deixa produção sem atualização; a mudança só pode ser
mergeada se o caminho até produção continuar funcionando.

**Independent Test**: disparar a pipeline de deploy a partir do branch da feature (com confirmação
do usuário) ou, antes disso, gerar a imagem da API localmente a partir de `backend/` e subir o
ambiente local com o compose.

**Acceptance Scenarios**:

1. **Given** a mudança aplicada, **When** a imagem da API é gerada, **Then** ela é gerada a partir
   de `backend/` e o conteúdo publicado é equivalente ao de antes (mesma aplicação, mesma porta,
   mesmas variáveis de ambiente).
2. **Given** a mudança aplicada, **When** o ambiente local sobe pelo compose, **Then** a API sobe e
   o `/health` responde com sucesso.
3. **Given** a pipeline de deploy disparada manualmente, **When** ela termina, **Then** os testes
   passam, as duas imagens são publicadas e o rollout da API e do frontend conclui com sucesso.
4. **Given** a mudança, **When** se compara o disparo da pipeline antes e depois, **Then** ela
   continua só manual (merge na `main` não publica).

---

### User Story 3 - Ferramentas, documentação e agentes apontam para os caminhos novos (Priority: P2)

Quem segue a documentação (README, guias em `docs/`, `CLAUDE.md`, `AGENTS.md`) ou as skills e
agentes do projeto encontra os caminhos novos e consegue executar os passos sem adaptar nada:
rodar a calibração, aplicar migrações, rodar testes de API, configurar `appsettings` locais.

**Why this priority**: o código funciona sem isso, mas instruções desatualizadas fazem pessoas e
agentes errarem; vem logo depois de garantir build e deploy.

**Independent Test**: buscar no repositório (fora do histórico das specs antigas) referências aos
caminhos antigos dos projetos .NET na raiz; não deve sobrar nenhuma em documentação ativa, scripts,
pipelines, configuração de agentes ou arquivos de ignore.

**Acceptance Scenarios**:

1. **Given** a documentação atualizada, **When** alguém segue o guia de calibração, **Then** os
   comandos funcionam com os caminhos em `backend/`.
2. **Given** os arquivos de configuração locais ignorados pelo git (segredos de testes de API e da
   calibração), **When** eles passam a ficar em `backend/`, **Then** continuam ignorados e nenhum
   segredo é versionado.
3. **Given** a constitution, **When** a mudança é concluída, **Then** o `TODO(layout-backend)` é
   removido e a tabela de agentes aponta o `dotnet-developer` e o `qa-developer` só para
   `backend/`.

---

### Edge Cases

- Arquivos locais não versionados nas pastas dos projetos (ex.: `appsettings.json` locais dos testes
  de API e da calibração, `bin/`, `obj/`): a mudança precisa orientar quem já tem um clone a
  movê-los ou recriá-los, e as regras de ignore precisam cobrir os caminhos novos.
- Branches abertos com mudanças nos arquivos antigos: o merge depois da mudança precisa ser possível
  com o git reconhecendo as renomeações; a feature não pode ser mesclada junto com outras mudanças
  de conteúdo nos mesmos arquivos.
- Migrações do banco: o histórico de migrações já aplicado em produção não pode mudar; mover os
  arquivos não pode gerar migração nova nem alterar nomes/IDs das existentes.
- Caminhos relativos dentro dos projetos (arquivos copiados para a saída, referências entre
  projetos, recursos embutidos): devem continuar resolvendo depois da mudança.
- Ferramentas na raiz que precisam continuar na raiz (versionamento, compose, pipelines,
  manifestos do cluster, configuração do WPP Connect): não são movidas, mas passam a apontar para
  `backend/` onde referenciam o backend.
- Especificações antigas em `specs/` citam os caminhos antigos: são registros históricos e não são
  reescritas.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Todo o código do backend — a solução, os projetos da API, das camadas (Application,
  Domain, DTO, Infra, Infra.Interfaces), o console, a calibração e os dois projetos de teste — MUST
  ficar em `backend/`, com os mesmos nomes de pasta e de projeto.
- **FR-002**: O Dockerfile da API MUST ficar em `backend/` e gerar a mesma imagem de antes a partir
  dessa pasta.
- **FR-003**: Arquivos exclusivos do backend que hoje estão na raiz — os scripts SQL avulsos
  (`scripts/`, `avabot.sql`) e os dados da calibração (`calibration/`) — MUST ir para `backend/`.
- **FR-004**: A raiz MUST conter só arquivos de repositório, documentação e infraestrutura:
  `frontend/`, `docs/`, `specs/`, `deploy/`, `.github/`, `bruno/`, `assets/`, arquivos de
  versionamento, compose, ambiente, WPP Connect, licença, README e arquivos de configuração de
  agentes/ferramentas.
- **FR-005**: As movimentações MUST ser registradas como renomeações no git, preservando o
  histórico de cada arquivo.
- **FR-006**: A mudança MUST ser só de localização: nenhuma alteração de comportamento, de
  dependências, de nomes de projetos/namespaces ou de migrações do banco.
- **FR-007**: A pipeline de deploy MUST rodar os testes unitários e gerar a imagem da API a partir
  de `backend/`, mantendo nomes e tags das imagens, secrets e o disparo só manual.
- **FR-008**: Os arquivos de compose MUST gerar a imagem da API a partir de `backend/`.
- **FR-009**: As regras de ignore do git e do Docker MUST cobrir os caminhos novos, garantindo que os
  arquivos locais com segredos continuem fora do controle de versão e da imagem.
- **FR-010**: README, guias em `docs/`, `CLAUDE.md`, `AGENTS.md`, skills e agentes do projeto que
  citam caminhos do backend MUST ser atualizados para `backend/`. Especificações antigas em
  `specs/` ficam como estão.
- **FR-011**: A constitution MUST ser emendada (PATCH) removendo o `TODO(layout-backend)` e as
  ressalvas de transição.
- **FR-012**: A mudança MUST ser entregue num PR próprio, sem outras alterações de conteúdo
  misturadas, para facilitar a revisão e o merge de outros branches.

### Key Entities

- **Componente backend**: conjunto da solução .NET, seus projetos, Dockerfile, scripts SQL e dados
  de calibração; passa a ter `backend/` como raiz.
- **Referências de caminho**: todo lugar fora do código que aponta para o backend (pipeline,
  compose, ignores, documentação, skills, agentes, constitution).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 0 projetos .NET e 0 arquivos de solução na raiz do repositório após a mudança.
- **SC-002**: A quantidade de testes unitários aprovados é igual antes e depois da mudança
  (nenhum teste a menos, nenhuma falha nova).
- **SC-003**: 0 referências aos caminhos antigos do backend em documentação ativa, scripts,
  pipelines, compose, ignores, skills e agentes (excluídas as specs históricas).
- **SC-004**: 100% dos arquivos movidos mantêm o histórico acessível pelo git.
- **SC-005**: O primeiro deploy manual após o merge conclui com sucesso, sem intervenção extra, e a
  API responde ao `/health` em produção.
- **SC-006**: 0 migrações novas ou alteradas no banco por causa da mudança.

## Assumptions

- `bruno/` (coleção de requisições da API) fica na raiz como ferramenta de teste/documentação, não
  como código do backend.
- `docker-compose*.yml`, `wppconnect.Dockerfile`, `wppconnect.config.js`, `.env*`, `GitVersion.yml`
  e `deploy/` são infraestrutura e ficam na raiz, ajustando só os caminhos para `backend/`.
- `agent_input/` e `assets/` não são código do backend e ficam na raiz.
- O frontend não muda: continua em `frontend/` e não depende de caminhos do backend.
- O versionamento (GitVersion) continua calculado na raiz do repositório e não é afetado.
- O ambiente local de quem roda o Claude Code não tem banco nem Docker; a validação de imagem,
  compose e deploy acontece no WSL2 ou na pipeline, com confirmação do usuário.
- O commit da mudança usa o prefixo `fix:`, conforme a convenção do projeto.
