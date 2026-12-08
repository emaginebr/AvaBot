import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import type { PurchaseListState } from '../../../hooks/usePurchases'
import { PaymentService } from '../../../Services/PaymentService'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { BillingCycle } from '../../../types/plan'
import type { AgentPurchaseInfo, PurchasePaymentStatus, PurchaseType } from '../../../types/purchase'
import type { AdminIconName } from '../AdminIcon'
import PaymentDialog from '../payments/PaymentDialog'
import type { PaymentDialogMode } from '../payments/PaymentDialog'
import { formatCardSummary } from '../payments/paymentFormat'
import Button from '../ui/Button'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Pagination from '../ui/Pagination'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import { useConfirm } from '../ui/useConfirm'

const TYPE_BADGES: Record<PurchaseType, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  upgrade: { label: 'Upgrade', tone: 'ok', icon: 'up' },
  downgrade: { label: 'Downgrade', tone: 'warn', icon: 'down' },
  cycle_change: { label: 'Troca de ciclo', tone: 'idle', icon: 'refresh' },
  token_pack: { label: 'Tokens avulsos', tone: 'info', icon: 'spark' },
  renewal: { label: 'Renovação', tone: 'info', icon: 'refresh' },
}

/** Badges da coluna "Pagamento" (contracts/ui.md). */
const PAYMENT_BADGES: Record<PurchasePaymentStatus, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  pending: { label: 'Aguardando pagamento', tone: 'warn', icon: 'clock' },
  paid: { label: 'Paga', tone: 'ok', icon: 'check' },
  refused: { label: 'Recusada', tone: 'err', icon: 'x' },
  refunded: { label: 'Estornada', tone: 'err', icon: 'back' },
  expired: { label: 'Expirada', tone: 'idle', icon: 'clock' },
  canceled: { label: 'Cancelada', tone: 'idle', icon: 'x' },
  review: { label: 'Em revisão', tone: 'orange', icon: 'eye' },
  not_charged: { label: 'Sem cobrança', tone: 'idle', icon: 'card' },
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

/** "PIX", "Boleto", "Cartão •••• 1234" ou "—". */
const formatMethod = (purchase: AgentPurchaseInfo) => {
  switch (purchase.paymentMethod) {
    case 'pix':
      return 'PIX'
    case 'boleto':
      return 'Boleto'
    case 'credit_card':
      return purchase.card?.last4 ? `Cartão •••• ${purchase.card.last4}` : 'Cartão'
    default:
      return null
  }
}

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
  onReopen: (row: AgentPurchaseInfo) => void
  onCancel: (row: AgentPurchaseInfo) => void
  cancelingId: number | null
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
    cell: (row) => (
      <span className={cx('tabular-nums', row.amount == null && 'text-ink-3')}>{formatAmount(row.amount, row.currency)}</span>
    ),
  },
  { key: 'by', header: 'Por', cell: (row) => row.createdBy ?? <span className="text-ink-3">—</span> },
  {
    key: 'payment',
    header: 'Pagamento',
    cell: (row) => {
      const badge = PAYMENT_BADGES[row.paymentStatus]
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
                  <Button size="sm" icon={row.paymentMethod === 'pix' ? 'qr' : 'file'} onClick={() => actions.onReopen(row)}>
                    {row.paymentMethod === 'pix' ? 'Ver PIX' : 'Ver boleto'}
                  </Button>
                )}
                {row.canCancel && (
                  <Button
                    size="sm"
                    variant="dangerGhost"
                    onClick={() => actions.onCancel(row)}
                    loading={actions.cancelingId === row.agentPurchaseId}
                    disabled={actions.cancelingId != null && actions.cancelingId !== row.agentPurchaseId}
                  >
                    Cancelar
                  </Button>
                )}
              </>
            ) : null,
        },
      ]
    : []),
]

/** Modo do diálogo para reabrir uma compra (só acompanha e cancela; não inicia cobrança nova). */
const dialogModeOf = (row: AgentPurchaseInfo, planKeyOf: (name: string | null) => string): PaymentDialogMode =>
  row.type === 'token_pack'
    ? { kind: 'tokens', agentId: row.agentId, tokens: row.tokens ?? 0 }
    : { kind: 'subscription', agentId: row.agentId, planKey: planKeyOf(row.toPlan ?? row.fromPlan), billingCycle: row.billingCycle ?? 'monthly' }

const dialogTitleOf = (row: AgentPurchaseInfo) => {
  if (row.type === 'token_pack') return row.tokens != null ? `Pagamento de ${integerFormat.format(row.tokens)} tokens` : 'Pagamento de tokens'
  const plan = row.toPlan ?? row.fromPlan
  if (row.type === 'renewal') return plan ? `Renovação do plano ${plan}` : 'Renovação do plano'
  return plan ? `Pagamento do plano ${plan}` : 'Pagamento do plano'
}

interface PurchaseHistoryTableProps {
  purchases: PurchaseListState
  /** Mostra a coluna Agente (página da conta). */
  showAgent?: boolean
  caption?: string
}

/**
 * Histórico de compras (trocas de plano, renovações e tokens avulsos), paginado, com a situação e a
 * forma do pagamento (feature 032). Nas compras pendentes: "Ver PIX"/"Ver boleto" reabre o
 * pagamento e "Cancelar" (só o dono) cancela a cobrança.
 */
const PurchaseHistoryTable = ({ purchases, showAgent = false, caption = 'Histórico de compras' }: PurchaseHistoryTableProps) => {
  const { items, total, page, pageSize, setPage, loading, refreshing, error, reload } = purchases
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const [reopened, setReopened] = useState<AgentPurchaseInfo | null>(null)
  const [cancelingId, setCancelingId] = useState<number | null>(null)
  const [confirm, confirmDialog] = useConfirm()
  const totalPages = Math.max(1, Math.ceil(total / pageSize))

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const planKeyOf = (name: string | null) => catalog?.plans.find((plan) => plan.name === name)?.key ?? name ?? ''

  const handleCancel = async (row: AgentPurchaseInfo) => {
    const ok = await confirm({
      title: 'Cancelar este pagamento?',
      message:
        row.paymentMethod === 'boleto'
          ? 'O boleto deixa de valer e a compra fica como cancelada. Se já pagou, não cancele: a compensação leva até 3 dias úteis.'
          : 'A cobrança deixa de valer e a compra fica como cancelada. Se já pagou, aguarde a confirmação.',
      confirmLabel: 'Cancelar pagamento',
      cancelLabel: 'Voltar',
    })
    if (!ok) return
    setCancelingId(row.agentPurchaseId)
    try {
      const result = await PaymentService.cancelPayment(row.agentPurchaseId)
      if (result.sucesso) toast.success('Pagamento cancelado.')
      else toast.error(result.mensagem || 'Não foi possível cancelar o pagamento.')
      reload()
    } finally {
      setCancelingId(null)
    }
  }

  const note = (
    <p className="m-0 mt-4 text-[12.5px] text-ink-3">
      Pagamentos processados pelo Asaas. Os dados do cartão não ficam guardados no AvaBot.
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
  const columns = buildColumns(showAgent, withActions, { onReopen: setReopened, onCancel: handleCancel, cancelingId })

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

      {reopened && (
        <PaymentDialog
          mode={dialogModeOf(reopened, planKeyOf)}
          purchaseId={reopened.agentPurchaseId}
          isOwner={Boolean(reopened.canCancel)}
          title={dialogTitleOf(reopened)}
          onClose={() => {
            setReopened(null)
            reload()
          }}
        />
      )}
      {confirmDialog}
    </>
  )
}

export default PurchaseHistoryTable
