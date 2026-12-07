import type { TokenUsageAgentInfo, TokenUsageTypeInfo } from '../../../types/tokenUsage'
import { fmtCompact, fmtInt, fmtPercent } from './format'

/** Agentes exibidos; o restante soma em "Outros". */
const TOP_AGENTS = 5

const TYPE_LABELS: Record<string, string> = {
  chat: 'Conversas',
  searchRewrite: 'Reescrita da busca',
  agentTest: 'Teste do agente',
  knowledgeIngestion: 'Base de conhecimento',
}

interface BreakdownRow {
  key: string
  label: string
  totalTokens: number
  share: number
}

interface TokenUsageBreakdownProps {
  byAgent: TokenUsageAgentInfo[]
  byType: TokenUsageTypeInfo[]
}

const BreakdownList = ({ title, rows }: { title: string; rows: BreakdownRow[] }) => (
  <div className="min-w-0">
    <h3 className="mb-2.5 text-[13px] font-medium text-ink-2">{title}</h3>
    <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
      {rows.map((row) => (
        <li key={row.key} className="min-w-0">
          <div className="flex items-baseline justify-between gap-3 text-[13px]">
            <span className="truncate text-ink">{row.label}</span>
            <span className="flex-none text-ink-2">
              <span className="font-ui-mono text-ink" title={`${fmtInt(row.totalTokens)} tokens`}>
                {fmtCompact(row.totalTokens)}
              </span>
              <span className="ml-1.5 text-xs text-ink-3">{fmtPercent(row.share, 0)}</span>
            </span>
          </div>
          <div aria-hidden="true" className="mt-1 h-1.5 overflow-hidden rounded-full bg-gray-100">
            <div className="h-full rounded-full bg-ava-600" style={{ width: `${Math.max(row.share * 100, row.totalTokens > 0 ? 1 : 0)}%` }} />
          </div>
        </li>
      ))}
    </ul>
  </div>
)

/** Divisão do consumo do período por agente e por tipo de uso (feature 026, US4). */
const TokenUsageBreakdown = ({ byAgent, byType }: TokenUsageBreakdownProps) => {
  const agentRows: BreakdownRow[] = byAgent.slice(0, TOP_AGENTS).map((a) => ({
    key: String(a.agentId),
    label: a.agentName,
    totalTokens: a.totalTokens,
    share: a.share,
  }))
  const rest = byAgent.slice(TOP_AGENTS)
  if (rest.length > 0) {
    agentRows.push({
      key: 'others',
      label: `Outros (${rest.length})`,
      totalTokens: rest.reduce((sum, a) => sum + a.totalTokens, 0),
      share: rest.reduce((sum, a) => sum + a.share, 0),
    })
  }

  const typeRows: BreakdownRow[] = byType.map((t) => ({
    key: t.type,
    label: TYPE_LABELS[t.type] ?? t.type,
    totalTokens: t.totalTokens,
    share: t.share,
  }))

  return (
    <div className="mt-5 grid grid-cols-1 gap-5 border-t border-gray-100 pt-4 md:grid-cols-2">
      <BreakdownList title="Por agente" rows={agentRows} />
      <BreakdownList title="Por tipo de uso" rows={typeRows} />
    </div>
  )
}

export default TokenUsageBreakdown
