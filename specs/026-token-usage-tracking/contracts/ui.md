# Contrato de UI: consumo de tokens no dashboard (026)

O cartão usa só os componentes existentes do dashboard (`DashboardCard`, `KpiCard`, `ChannelChart`,
`EmptyState`, `Skeleton`). Não há tela nova. O `ux-designer` revisa este contrato antes da
implementação; mudanças visuais pedidas por ele entram aqui.

## Posição

Um `DashboardCard` novo, **"Consumo de tokens"**, abaixo da linha de KPIs e acima do gráfico de
sessões. Ele obedece ao `PeriodToggle` do topo (7/14/30) como os demais blocos.

## Conteúdo do cartão

1. **Cabeçalho**: título "Consumo de tokens" e subtítulo "Últimos {N} dias · todos os seus agentes".
2. **Linha de números** (três itens):
   - **Total**: valor compacto (`fmtCompact`, por exemplo "1,4 mi") com `title` e `aria-label` no
     valor exato ("1.432.344 tokens"), mais o selo de variação do `KpiCard` ("+12,0%"). O selo some
     quando `changeRatio` é `null`.
   - **Entrada**: valor compacto e o percentual do total.
   - **Saída**: valor compacto e o percentual do total.
3. **Gráfico**: `ChannelChart` com as séries `input` ("Entrada", `var(--color-ava-700)`) e `output`
   ("Saída", `var(--color-ava-300)`), `unitLabel="tokens"` e `formatValue={fmtCompact}`.
   - A descrição para leitor de tela segue o modelo "Consumo de tokens por dia nos últimos 14 dias:
     total de 1,4 milhão; maior dia 03/12 com 210 mil."
   - As séries se distinguem pela legenda com o total e pela ordem fixa no empilhamento, além da cor
     (FR-016).
4. **Divisões** (P2), em duas colunas que viram uma só no celular:
   - **Por agente**: lista ordenada com nome, barra proporcional (largura = `share`) e valor
     compacto. Mostra os 5 maiores; os demais somam em "Outros".
   - **Por tipo de uso**: os rótulos são "Conversas" (`chat`), "Reescrita da busca"
     (`searchRewrite`), "Teste do agente" (`agentTest`) e "Base de conhecimento"
     (`knowledgeIngestion`), cada um com o percentual.

## Estados

| Estado | Exibição |
|---|---|
| Carregando | `Skeleton` no lugar dos números e do gráfico |
| Sem consumo no período | zeros nos números; `EmptyState` no lugar do gráfico: "Nenhuma consulta à IA nos últimos {N} dias. O consumo aparece aqui a partir da primeira conversa." |
| Erro | mensagem curta no cartão, com "Tentar de novo" (mesmo padrão do erro de agentes) |

## Formatação (`format.ts`)

`fmtCompact(n)`:
- abaixo de 1.000: `fmtInt` ("850");
- de mil a milhão: "345 mil" (com uma casa abaixo de 10: "1,2 mil");
- de milhão a bilhão: "1,4 mi";
- a partir de bilhão: "2,1 bi".

## Componentes e arquivos

| Arquivo | Papel |
|---|---|
| `frontend/src/types/tokenUsage.ts` | interfaces espelhando os DTOs |
| `frontend/src/Services/TokenUsageService.ts` | `getSummary(days)` via Fetch, com o header Bearer |
| `frontend/src/hooks/useTokenUsage.ts` | carrega pelo período e expõe `{ data, loading, error, reload }` |
| `frontend/src/components/admin/dashboard/TokenUsageCard.tsx` | cartão (números e gráfico) |
| `frontend/src/components/admin/dashboard/TokenUsageBreakdown.tsx` | divisões por agente e por tipo |
| `frontend/src/components/admin/dashboard/ChannelChart.tsx` | ganha a prop opcional `formatValue` (padrão `fmtInt`) |
| `frontend/src/components/admin/dashboard/format.ts` | ganha `fmtCompact` |
| `frontend/src/hooks/useChatWidget.ts` | acrescenta `&channel=widget` à URL do WebSocket |

O estado é local ao dashboard (hook, como `useAgentDashboard`); não há store Zustand novo, porque o
dado não é compartilhado com outras telas.
