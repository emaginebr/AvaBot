# Implementation Plan: Imagens prontas para o agente

**Branch**: `030-agent-preset-images` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/030-agent-preset-images/spec.md`

## Summary

O dono escolhe a imagem do agente numa galeria de personagens prontas (Ava e Bia), além do envio de
arquivo próprio que já existe (feature 028). A regra de plano é a mesma da imagem própria
(`customBranding`; Q2 = B).

As imagens vão embutidas na API com um catálogo em código (R2). A escolha fica numa coluna nova de
`avabot_agents` (R4). A rota pública `GET /agents/{slug}/image` passa a servir também a imagem pronta
(R1), por isso o chat, o widget e as listas não mudam. No painel, o cartão "Imagem do agente" ganha a
galeria e passa a aparecer para todos os membros, que só podem ver.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, recurso embutido (como
  `EmailTemplates` e `Prompts`).
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. Migração `AddAgentImagePreset`: coluna `image_preset varchar(40)` nula em
`avabot_agents`. As imagens prontas não vão para o banco.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`:
  - catálogo: recursos carregam, SHA-256 estável, ativas na ordem, inativa servida e fora da lista;
  - `AgentImageService`: escolher (dono, plano, chave inválida ou inativa, descarta a imagem própria,
    idempotente), enviar limpa a escolha, remover limpa tudo, `GetPublicAsync` e `GetImageUrlAsync`
    com imagem pronta, rebaixamento;
  - controller: rotas novas e validador.
- `AvaBot.Tests.API`: rotas novas; os testes compilam, mas não rodam sem banco local.
- Frontend: `tsc`, `npm run lint` e build.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s` (produção e homologação).

**Project Type**: web (backend + frontend).

**Performance Goals**: a imagem pronta sai da memória (carregada uma vez na subida), com ETag e cache de 5
minutos. O `imageUrl` não custa consulta a mais, porque a coluna vem com o agente.

**Constraints**:
- Imagens de 512×512 com até cerca de 300 KB cada (R3).
- O `AgentChatConfigInfo` público não ganha campos.

**Scale/Scope**:
- Backend: ~10 arquivos (2 imagens, catálogo, serviço, controller, DTO, validador, contexto, migração,
  perfil).
- Frontend: ~4 arquivos.
- 3 rotas novas e 3 alteradas; nenhuma página nova.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Clean Architecture | ✅ catálogo e serviço em `Application`; rota na `API`; coluna em `Domain` e `Infra` |
| EF Core, tabelas `avabot_*` snake_case, migração versionada | ✅ `image_preset` em `avabot_agents`, migração `AddAgentImagePreset` |
| FluentValidation nos DTOs de entrada | ✅ `AgentImagePresetSelectInfoValidator` |
| Envelope `Result` | ✅ |
| Isolamento por membro; ações sensíveis só do dono | ✅ só o dono troca; membros só veem |
| Regras de plano (feature 028) | ✅ `customBranding`, mesma policy da imagem própria |
| Recursos embutidos em `Application` (precedente: `EmailTemplates`) | ✅ `AgentImagePresets/` |
| Stack fechada | ✅ nenhuma dependência nova |
| Arquivos de ambiente só pelo devops-engineer | ✅ nenhum `appsettings` muda |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações.

## Project Structure

### Documentation (this feature)

```text
specs/030-agent-preset-images/
├── plan.md
├── research.md          # R1–R7
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/AgentImagePresetDTOs.cs                 # novo: AgentImagePresetInfo, AgentImagePresetSelectInfo
├── AvaBot.DTO/AgentDTOs.cs                            # AgentInfo.ImagePreset
├── AvaBot.DTO/PlanDTOs.cs (ou onde estiver)           # AgentImageUploadResultInfo.ImagePreset
├── AvaBot.Domain/Models/Agent.cs                      # ImagePreset
├── AvaBot.Infra/Context/AvaBotContext.cs              # image_preset
├── AvaBot.Infra/Migrations/*_AddAgentImagePreset.cs
├── AvaBot.Infra/Repository/AgentRepository.cs         # atualizar só ImagePreset, se preciso
├── AvaBot.Application/
│   ├── AgentImagePresets/ava.png, bia.png              # novos, recurso embutido (csproj)
│   ├── Services/Plans/AgentImagePresetCatalog.cs       # novo (singleton)
│   ├── Services/Plans/AgentImageService.cs             # SelectPresetAsync; upload/delete/get com preset
│   ├── Profiles/AgentProfile.cs                        # ImagePreset
│   └── DependencyInjection.cs
├── AvaBot.API/
│   ├── Controllers/AgentImageController.cs             # PUT .../image/preset, rotas /agent-image-presets
│   └── Validators/AgentImagePresetSelectInfoValidator.cs
├── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/agent.ts                                     # imagePreset; AgentImagePreset
├── Services/AgentImageService.ts                      # listPresets, selectPreset
├── components/admin/AgentImageField.tsx               # galeria, estados de membro e de plano
└── components/admin/AgentImagePresetPicker.tsx        # novo (radiogroup de miniaturas)
```

**Structure Decision**: web app existente (`backend/` + `frontend/`).

Responsáveis:
- `dotnet-developer`: backend, inclusive gerar as duas imagens de 512 px a partir das fotos de
  `agent_input/` (R3);
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `analyst`: atualiza `README.md` se ele citar a imagem do agente.

## Complexity Tracking

Sem violações a justificar.
