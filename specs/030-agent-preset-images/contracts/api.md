# Contrato da API: Imagens prontas para o agente

As respostas usam o envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`), em JSON camelCase. Plano
sem `customBranding` → 403 `plan_feature_unavailable` (feature 028).

## `GET /agent-image-presets` (JWT)

Personagens ativas, na ordem da galeria:

```json
{ "sucesso": true, "dados": [
  { "key": "ava", "name": "Ava", "imageUrl": "/agent-image-presets/ava/image?v=3f9a1c2e" },
  { "key": "bia", "name": "Bia", "imageUrl": "/agent-image-presets/bia/image?v=8b0d44e1" }
] }
```

## `GET /agent-image-presets/{key}/image` (anônimo)

Bytes da imagem, inclusive de personagem inativa, com ETag (SHA-256) e `Cache-Control: public,
max-age=300`. `If-None-Match` igual → 304. Chave desconhecida → 404.

## `PUT /agents/{id}/image/preset` (JWT, só o dono)

`{ "preset": "bia" }`

- Apaga a imagem própria, se houver, e grava a escolha.
- 200: `{ "imageUrl": "/agents/{slug}/image?v=8b0d44e1", "imagePreset": "bia" }`.
- Chave vazia, desconhecida ou inativa → 400 "Imagem não encontrada.".
- Não dono → 403 (`AgentOwnerRequiredException`); agente de outra conta → 404.
- Sem `customBranding` → 403 `plan_feature_unavailable`.
- Escolher a mesma de antes → 200 sem mudança.

## `PUT /agents/{id}/image` (alterado)

Mesmo contrato da feature 028; agora também limpa `imagePreset`. A resposta ganha `"imagePreset": null`.

## `DELETE /agents/{id}/image` (alterado)

Mesmo contrato; agora limpa a imagem própria **e** a escolha de imagem pronta.

## `GET /agents/{slug}/image` (alterado)

Com imagem pronta escolhida e plano com `customBranding`, serve os bytes da imagem pronta (ETag = SHA-256
dela). Nos outros casos, o comportamento não muda: imagem própria, 404 sem imagem, 404 sem plano e 404
com agente suspenso.

## `AgentInfo` (alterado)

Novo campo `imagePreset: string | null`. O `imageUrl` continua sendo o efetivo (nulo = padrão). O
`AgentChatConfigInfo` público não muda.
