import type { ChatBlocksPeriodInfo, ChatBlocksSummaryInfo } from '../../../types/aiConfig'
import { formatTokens } from '../ai/quotaFormat'
import { Card, CardHeader, CardSection } from '../ui/Card'

const TITLE_ID = 'seguranca-bloqueios-titulo'

const REASON_LABELS: Record<string, string> = {
  rate: 'Perguntas seguidas demais',
  session_total: 'Limite da conversa',
  size: 'Pergunta longa demais',
  daily_cap: 'Teto diário',
  balance: 'Sem saldo',
  sessions_per_origin: 'Conversas novas demais',
  connections: 'Conexões simultâneas demais',
}

const CHANNEL_LABELS: Record<string, string> = {
  web: 'Site',
  widget: 'Site',
  telegram: 'Telegram',
  whatsapp: 'WhatsApp',
  panel: 'Painel',
}

/** Soma por rótulo (site e widget viram "Site"), do maior para o menor. */
const labeled = (values: Record<string, number>, labels: Record<string, string>) => {
  const totals = new Map<string, number>()
  for (const [key, count] of Object.entries(values)) {
    const label = labels[key] ?? key
    totals.set(label, (totals.get(label) ?? 0) + count)
  }
  return [...totals.entries()].sort((a, b) => b[1] - a[1])
}

const BlocksPeriod = ({ title, period }: { title: string; period: ChatBlocksPeriodInfo }) => (
  <div className="min-w-0">
    <p className="m-0 text-[12.5px] font-medium text-ink-3">{title}</p>
    <p className="m-0 mt-1 font-brand text-[22px] font-semibold tabular-nums text-ink">{formatTokens(period.total)}</p>
    {period.total > 0 && (
      <ul className="m-0 mt-2 flex list-none flex-col gap-1 p-0 text-[13px] text-ink-2">
        {labeled(period.byReason, REASON_LABELS).map(([label, count]) => (
          <li key={label} className="flex justify-between gap-3">
            <span>{label}</span>
            <span className="tabular-nums">{formatTokens(count)}</span>
          </li>
        ))}
        <li className="mt-1 text-[12px] text-ink-3">
          {labeled(period.byChannel, CHANNEL_LABELS).map(([label, count]) => `${label}: ${formatTokens(count)}`).join(' · ')}
        </li>
      </ul>
    )}
  </div>
)

/** Feature 040 (US6), movido para "Segurança" na feature 041: perguntas recusadas hoje e no período. */
const ChatBlocksCard = ({ blocks }: { blocks: ChatBlocksSummaryInfo }) => (
  <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
    <CardHeader
      titleId={TITLE_ID}
      icon="alert"
      title="Perguntas bloqueadas"
      subtitle="Perguntas e conexões recusadas pelos limites, pelo teto diário ou por falta de saldo."
    />
    <CardSection>
      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
        <BlocksPeriod title="Hoje" period={blocks.today} />
        <BlocksPeriod title={`Últimos ${blocks.days} dias`} period={blocks.period} />
      </div>
    </CardSection>
  </Card>
)

export default ChatBlocksCard
