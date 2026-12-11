import { useEffect } from 'react'
import type { PurchaseListState } from '../../../hooks/usePurchases'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { BillingCycle } from '../../../types/plan'
import type { AgentPurchaseInfo, PurchaseType } from '../../../types/purchase'
import type { AdminIconName } from '../AdminIcon'
import { purchaseCheckoutUrl } from '../payments/checkout/checkoutParams'
import type { CheckoutOrigin } from '../payments/checkout/checkoutParams'
import { formatCardSummary } from '../payments/paymentFormat'
import { ButtonLink } from '../ui/Button'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Pagination from '../ui/Pagination'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import { purchaseCreditText, purchaseMethodLabel, purchasePaymentBadge } from './purchaseFormat'

const TYPE_BADGES: Record<PurchaseType, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  upgrade: { label: 'Upgrade', tone: 'ok', icon: 'up' },
  downgrade: { label: 'Downgrade', tone: 'warn', icon: 'down' },
  cycle_change: { label: 'Troca de ciclo', tone: 'idle', icon: 'refresh' },
  token_pack: { label: 'Tokens avulsos', tone: 'info', icon: 'spark' },
  renewal: { label: 'Renovação', tone: 'info', icon: 'refresh' },
}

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

/** "PIX", "Boleto", "Cartão •••• 1234" ou "—" (inclusive com o cartão salvo, feature 034). */
const formatMethod = (purchase: AgentPurchaseInfo) => purchaseMethodLabel(purchase)

/**
 * "Basic → Business, mensal", "Pro, mensal → anual", "Business, mensal" (renovação) ou
 * "5.000.000 tokens". Só existem dois ciclos, então a origem de uma troca de ciclo é o outro ciclo.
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
    case 'renewal': {
      const plan = purchase.toPlan ?? purchase.fromPlan ?? 'Plano'
      return cycle ? `${plan}, ${CYCLE_WORDS[cycle]}` : plan
    }
    default: {
      const plans = purchase.fromPlan ? `${purchase.fromPlan} → ${purchase.toPlan ?? '—'}` : purchase.toPlan ?? '—'
      return cycle ? `${plans}, ${CYCLE_WORDS[cycle]}` : plans
    }
  }
}

interface RowActions {
  /** Passo 4 do checkout da compra (`cancel`: com a confirmação de cancelamento aberta). */
  urlOf: (row: AgentPurchaseInfo, cancel?: boolean) => string
}

const hasActions = (row: AgentPurchaseInfo) => row.paymentStatus === 'pending' && Boolean(row.canReopen || row.canCancel)

const buildColumns = (showAgent: boolean, withActions: boolean, actions: RowActions): DataColumn<AgentPurchaseInfo>[] => [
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
    cell: (row) => {
      const credit = purchaseCreditText(row)
      return (
        <>
          <span className={cx('tabular-nums', row.amount == null && 'text-ink-3')}>{formatAmount(row.amount, row.currency)}</span>
          {credit && <span className="block text-[12px] text-ink-3 tabular-nums">{credit}</span>}
        </>
      )
    },
  },
  { key: 'by', header: 'Por', cell: (row) => row.createdBy ?? <span className="text-ink-3">—</span> },
  {
    key: 'payment',
    header: 'Pagamento',
    cell: (row) => {
      const badge = purchasePaymentBadge(row)
      return badge ? (
        <StatusBadge tone={badge.tone} icon={badge.icon} label={badge.label} />
      ) : (
        <StatusBadge tone="idle" icon="card" label={row.paymentStatus} />
      )
    },
  },
  {
    key: 'method',
    header: 'Forma',
    nowrap: true,
    cell: (row) => {
      const method = formatMethod(row)
      return method ? (
        <span title={row.paymentMethod === 'credit_card' && row.card ? formatCardSummary(row.card) : undefined}>{method}</span>
      ) : (
        <span className="text-ink-3">—</span>
      )
    },
  },
  ...(withActions
    ? [
        {
          key: 'actions',
          header: 'Ações',
          hideHeader: true,
          kind: 'actions' as const,
          cell: (row: AgentPurchaseInfo) =>
            hasActions(row) ? (
              <>
                {row.canReopen && (row.paymentMethod === 'pix' || row.paymentMethod === 'boleto') && (
                  <ButtonLink size="sm" icon={row.paymentMethod === 'pix' ? 'qr' : 'file'} to={actions.urlOf(row)}>
                    {row.paymentMethod === 'pix' ? 'Ver PIX' : 'Ver boleto'}
                  </ButtonLink>
                )}
                {row.canCancel && (
                  <ButtonLink size="sm" variant="dangerGhost" to={actions.urlOf(row, true)}>
                    Cancelar
                  </ButtonLink>
                )}
              </>
            ) : null,
        },
      ]
    : []),
]

interface PurchaseHistoryTableProps {
  purchases: PurchaseListState
  /** Mostra a coluna Agente (página da conta). */
  showAgent?: boolean
  caption?: string
}

/**
 * Histórico de compras (trocas de plano, renovações e tokens avulsos), paginado, com a situação e a
 * forma do pagamento (feature 032). Nas compras pendentes, "Ver PIX"/"Ver boleto" e "Cancelar" (só
 * o dono) levam ao passo 4 do checkout em página (design/plan-wizard §8.4).
 */
const PurchaseHistoryTable = ({ purchases, showAgent = false, caption = 'Histórico de compras' }: PurchaseHistoryTableProps) => {
  const { items, total, page, pageSize, setPage, loading, refreshing, error, reload } = purchases
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  const origin: CheckoutOrigin = showAgent ? 'compras' : 'plano'

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  /** Chave do plano pelo nome exibido (sem catálogo, o "Começar de novo" não aparece no checkout). */
  const planKeyOf = (name: string | null) => catalog?.plans.find((plan) => plan.name === name)?.key ?? null
  const urlOf = (row: AgentPurchaseInfo, cancel = false) => purchaseCheckoutUrl(row, planKeyOf, origin, cancel)

  const note = (
    <p className="m-0 mt-4 text-[12.5px] text-ink-3">
      Pagamentos processados por instituição de pagamento parceira. Os dados do cartão não ficam guardados no AvaBot.
    </p>
  )

  if (loading) return <LoadingState label="Carregando compras…" rows={4} />
  if (error && items.length === 0) {
    return <ErrorState title="Não foi possível carregar as compras." description={error} onRetry={reload} />
  }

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
  const withActions = items.some(hasActions)
  const columns = buildColumns(showAgent, withActions, { urlOf })

  return (
    <>
      <div aria-busy={refreshing || undefined} className={cx('transition-opacity motion-reduce:transition-none', refreshing && 'opacity-60')}>
        <DataTable columns={columns} rows={items} rowKey={(row) => row.agentPurchaseId} caption={caption} />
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
