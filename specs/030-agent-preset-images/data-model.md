# Data Model: Imagens prontas para o agente

## Agent (alterado), tabela `avabot_agents`

| Campo | Coluna | Tipo | Regra |
|---|---|---|---|
| `ImagePreset` | `image_preset` | `varchar(40)` nulo | Chave de uma imagem pronta do catálogo, inclusive de personagem inativa (R2) |

Migração `AddAgentImagePreset`: só a coluna nova, sem carga inicial.

## AgentImage (sem mudança), tabela `avabot_agent_images`

Continua guardando só a imagem própria enviada.

## AgentImagePreset (catálogo em código, sem tabela)

| Campo | Tipo | Exemplo |
|---|---|---|
| `Key` | string, minúsculas, estável | `ava`, `bia` |
| `Name` | string exibida | `Ava`, `Bia` |
| `ResourceName` | recurso embutido | `AvaBot.Application.AgentImagePresets.ava.jpg` |
| `ContentType` | string | `image/jpeg` |
| `Content` | bytes, carregados na subida | — |
| `Sha256` | hex minúsculo, calculado na subida | — |
| `Active` | bool; falso tira a personagem da galeria e mantém quem já usa | `true` |
| `Order` | int, ordem na galeria | 1, 2 |

## Estado da imagem de um agente

| `image_preset` | Linha em `avabot_agent_images` | Plano com `CustomBranding` | Resultado |
|---|---|---|---|
| nulo | não | — | imagem padrão (`imageUrl` nulo) |
| nulo | sim | sim | imagem própria |
| `ava` | não | sim | imagem pronta Ava |
| qualquer | qualquer | não | imagem padrão; a escolha fica guardada |

Transições:
- **Escolher pronta**: apaga a linha de `avabot_agent_images` e grava `image_preset`.
- **Enviar arquivo**: grava a linha e limpa `image_preset`.
- **Remover**: apaga a linha e limpa `image_preset`.

As três acontecem numa transação. Pelas regras acima, nunca coexistem uma chave e uma linha; se isso
acontecer por erro, a imagem pronta vale.

## DTOs

- `AgentInfo.ImagePreset` (string?, novo): a chave em uso, para o painel mostrar o nome. Não sai no
  `AgentChatConfigInfo` público.
- `AgentImagePresetInfo`: `{ key, name, imageUrl }` (`imageUrl` = `/agent-image-presets/{key}/image?v=...`).
- `AgentImagePresetSelectInfo`: `{ preset }`. FluentValidation: obrigatório, até 40 caracteres.
