# Research: Segurança configurável por agente

## R1. Onde guardar os limites

- **Decision**: 5 colunas `smallint` nulas em `avabot_agents` (`questions_per_minute`, `questions_per_session`, `sessions_per_hour_per_origin`, `connections_per_origin`, `messages_per_minute_per_contact`). Nulo = padrão de `ChatLimits`.
- **Rationale**: mesmo padrão do `daily_public_cap_percent` (feature 040). O agente já é carregado em toda ação, então ler os limites não custa consulta nova.
- **Alternatives**: tabela `agent_chat_limits` (chave/valor): mais flexível, mas exige join e não há outros limites previstos. JSONB: sem validação no banco.

## R2. Limitador com valor diferente por agente

- **Decision**: os métodos do `ChatRateLimiter` recebem o valor do limite, e a chave da partição passa a incluir o agente e o valor (`q:{agentId}:{limite}:{sessionId}`). Quando o dono muda o valor, a chave muda e nasce um limitador novo; o antigo fica ocioso e é descartado pelo próprio `PartitionedRateLimiter`.
- **Rationale**: o `PartitionedRateLimiter` fixa as opções na criação da partição; pôr o valor na chave é a forma mais simples de trocar o limite sem reiniciar (FR-005).
- **Consequência**: ao mudar o valor, a contagem da janela recomeça do zero para aquele agente. A spec foi ajustada (Edge Cases) para refletir isso; o impacto é no máximo uma janela (1 minuto ou 1 hora) a mais de folga.
- **Alternatives**: contadores próprios em `IMemoryCache` com limite lido a cada ação: preserva a contagem, mas reimplementa janela deslizante e concorrência que o runtime já oferece.

## R3. Conexões simultâneas por agente

- **Decision**: chave `c:{agentId}:{limite}:{origem}`. O agente já é resolvido pelo slug antes do upgrade do WebSocket.
- **Rationale**: FR-003 pede isolamento entre agentes; hoje um agente pode esgotar as conexões de outro para a mesma origem.

## R4. Registro de alteração

- **Decision**: tabela `avabot_agent_security_changes` (agente, usuário, configuração, valor anterior, valor novo, data). Uma linha por configuração que mudou num salvamento. O teto diário entra como `daily_cap_percent`.
- **Rationale**: FR-012; poucas escritas, consulta só pelo suporte.

## R5. Contrato do salvamento

- **Decision**: `PUT agents/{id}/chat-protection` recebe o estado completo (teto + 5 limites); nulo = padrão. O painel sempre envia todos os valores atuais, trocando só o que o dono editou.
- **Rationale**: um único endpoint, sem semântica de "campo ausente" vs "nulo". O único cliente é o painel (o MCP é só leitura).

## R6. Página "Segurança"

- **Decision**: nova rota `/admin/security`, item "Segurança" (ícone `shield`) no grupo Agentes, depois de "Aparência". O `ChatProtectionCard` da feature 040 é dividido em `DailyCapCard` e `ChatBlocksCard`, movidos para a página nova junto com o novo `ChatLimitsCard`. A página "Tokens" ganha um aviso com link para "Segurança".
