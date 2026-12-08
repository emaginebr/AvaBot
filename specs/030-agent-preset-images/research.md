# Research: Imagens prontas para o agente

## R1. Como servir a imagem pronta

- **Decision**: a rota pública atual `GET /agents/{slug}/image` passa a servir também a imagem pronta. O
  `imageUrl` continua `/agents/{slug}/image?v=<hash>`, e o `v` é o prefixo do SHA-256 da imagem pronta.
- **Rationale**: o chat do site, o widget instalado em sites de terceiros, o chat do painel e as listas já
  usam esse `imageUrl` e o `resolveUrl` do frontend, então nenhum consumidor muda. O ETag e o cache de 5
  minutos continuam valendo, e trocar de imagem muda o `v`, que fura o cache (FR-010).
- **Alternatives considered**:
  - URL estática do frontend (`/images/presets/ava.png`): exigiria tratar dois tipos de `imageUrl` no
    widget de terceiros e não respeitaria o plano na rota pública.
  - Copiar os bytes da imagem pronta para `avabot_agent_images`: duplica arquivos e impede trocar a foto
    de uma personagem para todos os agentes de uma vez.

## R2. Onde ficam as imagens e o catálogo

- **Decision**: as imagens ficam como recurso embutido em `backend/AvaBot.Application/AgentImagePresets/`
  (`ava.png`, `bia.png`), como os modelos de email da feature 025. Um catálogo em código,
  `AgentImagePresetCatalog` (singleton), lista chave, nome exibido, recurso e `Active`. Ele carrega os
  bytes e calcula o SHA-256 uma vez, na subida.
- **Rationale**:
  - A imagem precisa ir junto com a API para a rota pública funcionar em qualquer ambiente.
  - Acrescentar uma personagem é: um arquivo novo e uma linha nova no catálogo (FR-009, US3).
  - Retirar é marcar `Active = false`: a personagem sai da galeria, mas continua servida a quem já a
    usa.
  - Como o catálogo fica em código, nenhum `appsettings` muda.
- **Alternatives considered**:
  - Catálogo em `appsettings` (como `Plans`): exige o devops-engineer em cada ambiente e não evita
    publicar a imagem junto com o código.
  - Tabela no banco: precisaria de tela de administração, fora do escopo.

## R3. Preparo dos arquivos

- **Decision** (revista em 2026-12-08, a pedido do usuário): usar as mesmas fotos do chat da landing, `frontend/public/ava-foto.png` e `frontend/public/biia-foto.png`, copiadas como `ava.png` e `bia.png`. A decisão original era um retrato quadrado de 512×512, recortado no rosto e nos ombros, em JPEG (qualidade 90), com cerca de 40 KB
  KB.
  - **Ava**: gerado de `agent_input/ava/fotos/ava-inicial.png` (alta resolução).
  - **Bia**: gerado de `agent_input/biia/fotos/Biia (6).png` (retrato frontal, fundo claro, mesma roupa
    do `biia-foto.png` do site).
  - O recorte é feito uma vez, por script, na implementação.
- **Rationale**:
  - `ava.png` e `biia-foto.png` têm só 220–252 px e ficam borrados na prévia de 72 px em telas de alta
    densidade.
  - 512 px cobre o maior uso, que é o cabeçalho do chat.
- **Alternatives considered**:
  - Usar `ava-foto.png` e `biia-foto.png` direto: são pequenos demais.
  - Usar as fotos originais de 5–8 MB: pesadas demais para o chat.

## R4. Onde guardar a escolha

- **Decision**: coluna `image_preset varchar(40)` nula em `avabot_agents`, com a chave da imagem pronta.
- **Rationale**: o agente já vem carregado em todos os pontos que montam o `imageUrl`, inclusive nas
  listas, então a escolha não custa consulta a mais.
- **Exclusividade (FR-005)**:
  - Escolher uma imagem pronta apaga a linha de `avabot_agent_images` e grava a chave.
  - Enviar arquivo limpa a chave.
  - Remover limpa as duas.
  - Cada operação acontece numa transação.
- **Alternatives considered**: guardar a chave em `avabot_agent_images` (com `content` nulo) mistura dois
  conceitos numa tabela feita para bytes.

## R5. Regra de plano e rebaixamento (Q2 = B)

- **Decision**:
  - Escolher uma imagem pronta exige `CustomBranding`, com o mesmo `_policy.Ensure` do envio (403
    `plan_feature_unavailable`).
  - Sem o recurso, `GetImageUrlAsync` devolve nulo e a rota pública devolve 404, então o cliente usa a
    padrão.
  - A chave fica guardada e volta a valer se o plano recuperar o recurso.
- **Rationale**: é a regra já usada para a imagem própria, e o rebaixamento não apaga nada.

## R6. Quem vê e quem troca (US2)

- **Decision**:
  - Só o dono troca, com o mesmo `LoadOwnedAsync`.
  - Os membros veem a imagem e o nome da opção em uso, que vem no novo campo `imagePreset` do
    `AgentInfo`.
  - Imagem própria = `imageUrl` preenchido com `imagePreset` nulo.
  - O cartão do frontend passa a aparecer para todos os membros e esconde as ações de quem não é dono.

## R7. Lista de opções para a galeria

- **Decision**:
  - `GET /agent-image-presets` (autenticado) lista as personagens ativas com chave, nome e `imageUrl` de
    prévia.
  - `GET /agent-image-presets/{key}/image` (anônimo, com ETag) serve a prévia, inclusive de personagens
    inativas.
- **Rationale**: a galeria funciona antes de o agente ter imagem e mesmo com o plano travado, para mostrar
  o que o plano libera.
