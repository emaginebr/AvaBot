import type { PurchaseListState } from '../../../hooks/usePurchases'
import type { BillingCycle } from '../../../types/plan'
import type { AgentPurchaseInfo, PurchaseType } from '../../../types/purchase'
import type { AdminIconName } from '../AdminIcon'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Pagination from '../ui/Pagination'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { cx } from '../ui/cx'

const TYPE_BADGES: Record<PurchaseType, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  upgrade: { label: 'Upgrade', tone: 'ok', icon: 'up' },
  downgrade: { label: 'Downgrade', tone: 'warn', icon: 'down' },
  cycle_change: { label: 'Troca de ciclo', tone: 'idle', icon: 'refresh' },
  token_pack: { label: 'Tokens avulsos', tone: 'info', icon: 'spark' },
}

const PAYMENT_LABELS: Record<string, string> = { not_charged: 'Sem cobrança' }

const CYCLE_WORDS: Record<BillingCycle, string> = { monthly: 'mensal', annual: 'anual' }
const OTHER_CYCLE: Record<BillingCycle, BillingCycle> = { monthly: 'annual', annual: 'monthly' }

const integerFormat = new Intl.NumberFormat('pt-BR')
const timeFormat: Intl.DateTimeFormatOptions = { hour: '2-digit', minute: '2-digit' }

/** "08/12/2026 10:00". */
const formatDateTime = (iso: string) => {
  const date = new Date(iso)
  return `${date.toLocaleDateString('pt-BR')} ${date.toLocaleTimeString('pt-BR', timeFormat)}`
}

/** "R$ 990,00" ou "—" sem valor. */
const formatAmount = (amount: number | null, currency: string) =>
  amount == null
    ? '—'
    : new Intl.NumberFormat('pt-BR', { style: 'currency', currency: currency || 'BRL' }).format(amount)

/**
 * "Basic → Business, mensal", "Pro, mensal → anual" ou "5.000.000 tokens".
 * Só existem dois ciclos, então a origem de uma troca de ciclo é o outro ciclo.
 */
const describePurchase = (purchase: AgentPurchaseInfo): string => {
  const cycle = purchase.billingCycle
  switch (purchase.type) {
    case 'token_pack':
      return purchase.tokens != null ? `${integerFormat.format(purchase.tokens)} tokens` : 'Tokens avulsos'
    case 'cycle_change': {
      const plan = purchase.toPlan ?? purchase.fromPlan
      const change = cycle ? `${CYCLE_WORDS[OTHER_CYCLE[cycle]]} → ${CYCLE_WORDS[cycle]}` : null
      return [plan, change].filter(Boolean).join(', ') || 'Troca de ciclo'
    }
    default: {
      const plans = purchase.fromPlan ? `${purchase.fromPlan} → ${purchase.toPlan ?? '—'}` : purchase.toPlan ?? '—'
      return cycle ? `${plans}, ${CYCLE_WORDS[cycle]}` : plans
    }
  }
}

const buildColumns = (showAgent: boolean): DataColumn<AgentPurchaseInfo>[] => [
  {
    key: 'date',
    header: 'Data',
    kind: 'main',
    cell: (row) => <span className="font-ui-mono text-[12.5px] whitespace-nowrap tabular-nums text-ink-2">{formatDateTime(row.createdAt)}</span>,
  },
  ...(showAgent
    ? [{ key: 'agent', header: 'Agente', cell: (row: AgentPurchaseInfo) => <b className="font-semibold">{row.agentName}</b> }]
    : []),
  {
    key: 'type',
    header: 'Tipo',
    cell: (row) => {
      const badge = TYPE_BADGES[row.type]
      return badge ? <StatusBadge tone={badge.tone} icon={badge.icon} label={badge.label} /> : row.type
    },
  },
  { key: 'description', header: 'Descrição', cell: (row) => describePurchase(row) },
  {
    key: 'amount',
    header: 'Valor',
    align: 'right',
    nowrap: true,
    cell: (row) => (
      <span className={cx('tabular-nums', row.amount == null && 'text-ink-3')}>{formatAmount(row.amount, row.currency)}</span>
    ),
  },
  { key: 'by', header: 'Por', cell: (row) => row.createdBy ?? <span className="text-ink-3">—</span> },
  {
    key: 'payment',
    header: 'Pagamento',
    cell: (row) => <StatusBadge tone="idle" icon="card" label={PAYMENT_LABELS[row.paymentStatus] ?? row.paymentStatus} />,
  },
]

interface PurchaseHistoryTableProps {
  purchases: PurchaseListState
  /** Mostra a coluna Agente (página da conta). */
  showAgent?: boolean
  caption?: string
}

/** Histórico de compras (trocas de plano e tokens avulsos), paginado. */
const PurchaseHistoryTable = ({ purchases, showAgent = false, caption = 'Histórico de compras' }: PurchaseHistoryTableProps) => {
  const { items, total, page, pageSize, setPage, loading, refreshing, error, reload } = purchases
  const totalPages = Math.max(1, Math.ceil(total / pageSize))

  if (loading) return <LoadingState label="Carregando compras…" rows={4} />
  if (error && items.length === 0) {
    return <ErrorState title="Não foi possível carregar as compras." description={error} onRetry={reload} />
  }

  const note = <p className="m-0 mt-4 text-[12.5px] text-ink-3">A cobrança ainda não está ativa: nenhuma compra foi cobrada.</p>

  if (items.length === 0) {
    return (
      <>
        <EmptyState icon="card" title="Nenhuma compra ainda. Trocas de plano e tokens avulsos aparecem aqui." />
        {note}
      </>
    )
  }

  const first = (page - 1) * pageSize + 1
  const last = Math.min(page * pageSize, total)

  return (
    <>
      <div aria-busy={refreshing || undefined} className={cx('transition-opacity motion-reduce:transition-none', refreshing && 'opacity-60')}>
        <DataTable columns={buildColumns(showAgent)} rows={items} rowKey={(row) => row.agentPurchaseId} caption={caption} />
      </div>
      <Pagination
        label="Paginação do histórico de compras"
        summary={`${first}–${last} de ${total}`}
        onPrevious={() => setPage(page - 1)}
        onNext={() => setPage(page + 1)}
        previousDisabled={page <= 1 || refreshing}
        nextDisabled={page >= totalPages || refreshing}
      />
      {note}
    </>
  )
}

export default PurchaseHistoryTable
