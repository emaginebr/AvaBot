import type { ReactNode } from 'react'
import type { TokenUsageSummaryInfo } from '../../../types/tokenUsage'
import AdminIcon from '../AdminIcon'
import Skeleton from '../ui/Skeleton'
import ChannelChart from './ChannelChart'
import type { ChartDay, ChartSeries } from './ChannelChart'
import DashboardCard from './DashboardCard'
import EmptyState from './EmptyState'
import TokenUsageBreakdown from './TokenUsageBreakdown'
import { fmtCompact, fmtDayLong, fmtInt, fmtPercent, plural } from './format'

const SERIES: ChartSeries[] = [
  { key: 'input', label: 'Entrada', color: 'var(--color-ava-700)' },
  { key: 'output', label: 'Saída', color: 'var(--color-ava-300)' },
]

/** "2026-12-03" → Date local do mesmo dia (sem deslocar pelo fuso). */
const parseDay = (value: string): Date => {
  const [y, m, d] = value.split('-').map(Number)
  return new Date(y, m - 1, d)
}

interface TokenUsageCardProps {
  period: number
  data: TokenUsageSummaryInfo | null
  loading: boolean
  error: string | null
  onRetry: () => void
}

interface FigureProps {
  label: string
  value: number
  children?: ReactNode
}

/** Número do cartão: compacto na tela, exato no title e para leitores de tela. */
const Figure = ({ label, value, children }: FigureProps) => (
  <div className="min-w-0">
    <p className="text-[12.5px] text-ink-3">{label}</p>
    <p className="mt-1 flex flex-wrap items-center gap-2">
      <span
        className="font-ui-mono text-[26px] leading-none font-semibold tracking-[-0.01em] text-ink tabular-nums"
        title={`${fmtInt(value)} tokens`}
        aria-label={`${fmtInt(value)} tokens`}
      >
        {fmtCompact(value)}
      </span>
      {children}
    </p>
  </div>
)

/** Variação sobre o período anterior. Neutra: gastar mais não é bom nem ruim por si só. */
const ChangeBadge = ({ ratio, period }: { ratio: number; period: number }) => (
  <span
    className="inline-flex items-center gap-[3px] rounded-full bg-ava-50 px-2 py-0.5 text-xs font-medium text-ava-800"
    title={`em relação aos ${period} dias anteriores`}
  >
    <AdminIcon name={ratio >= 0 ? 'up' : 'down'} className="h-3 w-3" />
    <span className="sr-only">{ratio >= 0 ? 'Alta de' : 'Queda de'}</span>
    {fmtPercent(Math.abs(ratio))}
    <span className="sr-only">em relação aos {period} dias anteriores</span>
  </span>
)

const describeChart = (data: TokenUsageSummaryInfo): string => {
  const peak = data.daily.reduce((best, day) => (day.totalTokens > best.totalTokens ? day : best), data.daily[0])
  const peakText = peak && peak.totalTokens > 0
    ? ` Maior dia: ${fmtDayLong(parseDay(peak.date))}, com ${fmtInt(peak.totalTokens)} tokens.`
    : ''
  return `Gráfico de barras empilhadas com os tokens de entrada e de saída por dia nos últimos ${data.days} dias. Total de ${fmtInt(data.total.totalTokens)} tokens.${peakText}`
}

/** Cartão "Consumo de tokens" do dashboard (feature 026, contracts/ui.md). */
const TokenUsageCard = ({ period, data, loading, error, onRetry }: TokenUsageCardProps) => {
  const subtitle = `Últimos ${period} dias · todos os seus agentes`

  if (error && !loading) {
    return (
      <DashboardCard title="Consumo de tokens" subtitle={subtitle}>
        <div role="alert" className="flex flex-wrap items-center gap-3 rounded-xl border border-[#f6c9c5] bg-err-bg px-4 py-3 text-[13px] text-err">
          {error}
          <button type="button" onClick={onRetry} className="ml-auto font-medium underline underline-offset-2">
            Tentar de novo
          </button>
        </div>
      </DashboardCard>
    )
  }

  if (loading || !data) {
    return (
      <DashboardCard title="Consumo de tokens" subtitle={subtitle}>
        <div role="status">
          <span className="sr-only">Carregando consumo de tokens…</span>
          <div className="mb-5 grid grid-cols-3 gap-4">
            <Skeleton className="h-12 w-full" />
            <Skeleton className="h-12 w-full" />
            <Skeleton className="h-12 w-full" />
          </div>
          <Skeleton className="h-[260px] w-full" />
        </div>
      </DashboardCard>
    )
  }

  const { total } = data
  const share = (part: number) => (total.totalTokens > 0 ? part / total.totalTokens : 0)
  const days: ChartDay[] = data.daily.map((day) => ({
    date: parseDay(day.date),
    values: { input: day.inputTokens, output: day.outputTokens },
  }))

  return (
    <DashboardCard title="Consumo de tokens" subtitle={subtitle}>
      <div className="mb-5 grid grid-cols-1 gap-4 sm:grid-cols-3">
        <Figure label="Total" value={total.totalTokens}>
          {data.changeRatio !== null && <ChangeBadge ratio={data.changeRatio} period={period} />}
        </Figure>
        <Figure label="Entrada" value={total.inputTokens}>
          <span className="text-xs text-ink-3">{fmtPercent(share(total.inputTokens), 0)}</span>
        </Figure>
        <Figure label="Saída" value={total.outputTokens}>
          <span className="text-xs text-ink-3">{fmtPercent(share(total.outputTokens), 0)}</span>
        </Figure>
      </div>

      {total.totalTokens === 0 ? (
        <EmptyState>
          Nenhuma consulta à IA nos últimos {period} dias. O consumo aparece aqui a partir da primeira conversa.
        </EmptyState>
      ) : (
        <>
          <ChannelChart
            days={days}
            series={SERIES}
            unitLabel="tokens"
            formatValue={fmtCompact}
            description={describeChart(data)}
          />
          <TokenUsageBreakdown byAgent={data.byAgent} byType={data.byType} />
        </>
      )}

      <p className="mt-3 text-xs text-ink-3">
        {plural(total.requests, 'consulta à IA', 'consultas à IA')} no período. Dias contados no horário de Brasília.
      </p>
    </DashboardCard>
  )
}

export default TokenUsageCard
