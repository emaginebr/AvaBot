import type { TokenLotListState } from '../../../hooks/useTokenLots'
import type { TokenLotInfo, TokenLotStatus } from '../../../types/tokenLot'
import AdminIcon from '../AdminIcon'
import type { AdminIconName } from '../AdminIcon'
import { formatTokenDate, formatTokenDateTime, formatTokens } from '../ai/quotaFormat'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Pagination from '../ui/Pagination'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { cx } from '../ui/cx'

/** Situação de cada lote: sempre ícone + texto. */
const LOT_BADGES: Record<TokenLotStatus, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  active: { label: 'Ativo', tone: 'ok', icon: 'check' },
  exhausted: { label: 'Esgotado', tone: 'idle', icon: 'down' },
  expired: { label: 'Expirado', tone: 'warn', icon: 'clock' },
  refunded: { label: 'Estornado', tone: 'err', icon: 'refresh' },
  replaced: { label: 'Substituído', tone: 'info', icon: 'up' },
}

const LotBadge = ({ status }: { status: string }) => {
  const badge = LOT_BADGES[status as TokenLotStatus]
  return badge ? <StatusBadge tone={badge.tone} icon={badge.icon} label={badge.label} /> : <StatusBadge tone="idle" label={status} />
}

const ExpiringSoon = () => <StatusBadge tone="orange" icon="clock" label="Expira em breve" />

const originLabel = (lot: TokenLotInfo) =>
  lot.source === 'plan' ? (lot.planName ? `Plano ${lot.planName}` : 'Plano') : 'Compra'

/** Restantes; nos expirados, o que venceu; nos estornados e substituídos, o que foi retirado. */
const RemainingCell = ({ lot }: { lot: TokenLotInfo }) => {
  if (lot.status === 'expired') return <span className="text-ink-3">{formatTokens(lot.tokensExpired)} expirados</span>
  if (lot.status === 'refunded' || lot.status === 'replaced')
    return <span className="text-ink-3">{formatTokens(lot.tokensRevoked)} retirados</span>
  return (
    <span className={cx('font-semibold', lot.tokensRemaining > 0 ? 'text-ink' : 'text-ink-3')}>
      {formatTokens(lot.tokensRemaining)}
    </span>
  )
}

const MONO = 'font-ui-mono tabular-nums'

const COLUMNS: DataColumn<TokenLotInfo>[] = [
  {
    key: 'origin',
    header: 'Origem',
    kind: 'main',
    cell: (lot) => (
      <span className="flex items-center justify-between gap-2">
        <span className="flex min-w-0 items-center gap-2.5">
          <span
            aria-hidden="true"
            className={cx(
              'grid h-7 w-7 flex-none place-items-center rounded-lg',
              lot.source === 'plan' ? 'bg-ava-50 text-ava-700' : 'bg-gray-100 text-ink-2',
            )}
          >
            <AdminIcon name={lot.source === 'plan' ? 'card' : 'plus'} className="h-4 w-4" />
          </span>
          <b className="font-semibold">{originLabel(lot)}</b>
        </span>
        {/* No celular a coluna Situação some: o selo vai para o título do cartão. */}
        <span className="md:hidden">
          <LotBadge status={lot.status} />
        </span>
      </span>
    ),
  },
  {
    key: 'granted',
    header: 'Recebidos',
    align: 'right',
    nowrap: true,
    cell: (lot) => <span className={MONO}>{formatTokens(lot.tokensGranted)}</span>,
  },
  {
    key: 'used',
    header: 'Usados',
    align: 'right',
    nowrap: true,
    cell: (lot) => <span className={MONO}>{formatTokens(lot.tokensUsed)}</span>,
  },
  {
    key: 'remaining',
    header: 'Restantes',
    align: 'right',
    nowrap: true,
    cell: (lot) => (
      <span className={MONO}>
        <RemainingCell lot={lot} />
      </span>
    ),
  },
  {
    key: 'startsAt',
    header: 'Recebido em',
    nowrap: true,
    cell: (lot) => <span className={cx(MONO, 'text-[12.5px] text-ink-2')}>{formatTokenDate(lot.startsAt)}</span>,
  },
  {
    key: 'expiresAt',
    header: 'Expira em',
    nowrap: true,
    cell: (lot) => (
      <span className="inline-flex flex-col items-start gap-1 max-md:flex-row max-md:flex-wrap max-md:items-center max-md:justify-end">
        <span className={cx(MONO, 'text-[12.5px] text-ink-2')}>{formatTokenDateTime(lot.expiresAt)}</span>
        {lot.expiringSoon && <ExpiringSoon />}
      </span>
    ),
  },
  {
    key: 'status',
    header: 'Situação',
    // A célula do DataTable vira flex no celular; o important garante que a coluna some.
    className: 'max-md:hidden!',
    cell: (lot) => <LotBadge status={lot.status} />,
  },
]

const expiringRow = (lot: TokenLotInfo) =>
  lot.expiringSoon ? 'bg-[#fffaf0] hover:bg-[#fff4de] max-md:border-[#f3d79b]!' : undefined

interface TokenLotsTableProps {
  lots: TokenLotListState
}

/**
 * Lotes de tokens do agente (feature 033, design/spec.md §2.4): origem, recebidos, usados,
 * restantes, datas e situação, com destaque nos que expiram em até 7 dias. Abaixo de md a tabela
 * vira cartões (padrão do `DataTable`).
 */
const TokenLotsTable = ({ lots }: TokenLotsTableProps) => {
  const { items, total, page, pageSize, setPage, loading, refreshing, error, reload } = lots
  const totalPages = Math.max(1, Math.ceil(total / pageSize))

  if (loading) return <LoadingState label="Carregando lotes…" rows={4} />
  if (error && items.length === 0) {
    return <ErrorState title="Não foi possível carregar os lotes." description={error} onRetry={reload} />
  }
  if (items.length === 0) return <EmptyState icon="database" title="Nenhum token recebido ainda." />

  const first = (page - 1) * pageSize + 1
  const last = Math.min(page * pageSize, total)

  return (
    <>
      {error && (
        <Alert
          tone="err"
          live
          className="mb-4"
          action={
            <Button size="sm" icon="refresh" onClick={reload}>
              Tentar de novo
            </Button>
          }
        >
          {error}
        </Alert>
      )}
      <div aria-busy={refreshing || undefined} className={cx('transition-opacity motion-reduce:transition-none', refreshing && 'opacity-60')}>
        <DataTable columns={COLUMNS} rows={items} rowKey={(lot) => lot.lotId} caption="Lotes de tokens" rowClassName={expiringRow} />
      </div>
      <Pagination
        label="Paginação dos lotes de tokens"
        summary={`${first}–${last} de ${total}`}
        onPrevious={() => setPage(page - 1)}
        onNext={() => setPage(page + 1)}
        previousDisabled={page <= 1 || refreshing}
        nextDisabled={page >= totalPages || refreshing}
      />
    </>
  )
}

export default TokenLotsTable
