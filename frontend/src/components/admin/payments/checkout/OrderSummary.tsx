import { Fragment } from 'react'
import type { ReactNode } from 'react'
import type { CardSummaryInfo, PaymentMethod } from '../../../../types/payment'
import { PAYMENT_METHOD_LABELS } from '../../../../types/payment'
import AdminIcon from '../../AdminIcon'
import Skeleton from '../../ui/Skeleton'
import { cx } from '../../ui/cx'
import { cardBrandName, formatBrl } from '../paymentFormat'

export interface OrderSummaryLine {
  label: string
  value: ReactNode
  numeric?: boolean
  /** Feature 035: crédito (valor negativo em `text-ok`). */
  tone?: 'credit'
}

export interface OrderSummaryTotal {
  amount: number | null
  unit?: 'por mês' | 'por ano' | null
  note?: string | null
  /** Feature 035: rótulo do total (padrão "Total"; "Total a pagar", "Cobrança agora"). */
  label?: string
  /** Feature 035: nota do mínimo de cobrança (aviso compacto sob o total). */
  minimumNote?: string | null
}

interface OrderSummaryProps {
  variant: 'full' | 'compact'
  lines: OrderSummaryLine[]
  /** Sem `total`, o bloco do total não aparece (ex.: "Trocar cartão"). */
  total?: OrderSummaryTotal
  /** Forma escolhida (aparece depois do passo 3). */
  method?: PaymentMethod | null
  card?: CardSummaryInfo | null
  loading?: boolean
  /** Título do resumo completo (padrão "Resumo do pedido"). */
  title?: string
  /** Rótulo da linha recolhida (padrão "Resumo"). */
  compactLabel?: string
  /** Item na linha recolhida: "Business · mensal". */
  compactItem?: string
  /** id do título (aria-labelledby do aside). */
  titleId?: string
  /** Feature 035: selo do tipo de troca, à direita do título (e no topo da versão compacta aberta). */
  badge?: ReactNode
  /** Feature 035: aviso de privacidade do pagamento (some nos casos sem cobrança). */
  showPrivacy?: boolean
}

const methodText = (method: PaymentMethod, card?: CardSummaryInfo | null) =>
  method === 'credit_card' && card?.last4 ? `${cardBrandName(card.brand)} •••• ${card.last4}` : PAYMENT_METHOD_LABELS[method]

const PRIVACY_NOTE =
  'Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot.'

/**
 * Resumo do pedido do checkout (design/plan-wizard §6.2): coluna lateral fixa no desktop
 * (`full`) e `<details>` recolhível acima do passo no celular (`compact`). O total nunca some.
 */
const OrderSummary = ({
  variant,
  lines,
  total,
  method,
  card,
  loading = false,
  title = 'Resumo do pedido',
  compactLabel = 'Resumo',
  compactItem,
  titleId = 'checkout-resumo-titulo',
  badge,
  showPrivacy = true,
}: OrderSummaryProps) => {
  const allLines: OrderSummaryLine[] = method ? [...lines, { label: 'Forma', value: methodText(method, card) }] : lines
  const totalValue = total ? (loading || total.amount == null ? null : formatBrl(total.amount)) : undefined

  // Feature 035 (design D6): o rótulo quebra linha; o valor não.
  const list = (
    <dl className="m-0 grid grid-cols-[minmax(0,1fr)_auto] gap-x-3 gap-y-2 text-[13px]">
      {allLines.map((line) => (
        <Fragment key={line.label}>
          <dt className="text-ink-3">{line.label}</dt>
          <dd
            className={cx(
              'm-0 text-right font-medium',
              line.tone === 'credit' ? 'text-ok' : 'text-ink',
              line.numeric ? 'font-ui-mono whitespace-nowrap tabular-nums' : '[overflow-wrap:anywhere]',
            )}
          >
            {loading ? <Skeleton className="ml-auto h-4 w-20" /> : line.value}
          </dd>
        </Fragment>
      ))}
    </dl>
  )

  const totalBlock = total && (
    <div className="mt-4 border-t border-gray-100 pt-4">
      <p className="m-0 text-[13px] text-ink-2">{total.label ?? 'Total'}</p>
      <p className="m-0 flex flex-wrap items-baseline gap-1.5">
        {totalValue == null ? (
          <Skeleton className="h-7 w-28" />
        ) : (
          <span className="font-brand text-[26px] font-semibold tracking-[-0.02em] tabular-nums text-ink">{totalValue}</span>
        )}
        {total.unit && <span className="text-[12.5px] text-ink-3">{total.unit}</span>}
      </p>
      {total.note && <p className="m-0 text-[12px] text-ink-3">{total.note}</p>}
      {total.minimumNote && (
        // O `Alert` compacto do design, sem as classes padrão (o `cx` não resolve conflitos do Tailwind).
        <div className="mt-2.5 flex items-start gap-2.5 rounded-xl border border-ava-200 bg-ava-50 px-3 py-2 text-[12px] text-ava-900">
          <AdminIcon name="info" className="mt-px h-4 w-4" />
          <div className="min-w-0 flex-1">{total.minimumNote}</div>
        </div>
      )}
    </div>
  )

  const privacy = showPrivacy && (
    <p className="m-0 mt-4 flex gap-2 rounded-xl bg-gray-50 px-3.5 py-3 text-[12px] text-ink-2">
      <AdminIcon name="shield" className="mt-0.5 h-4 w-4 text-ok" />
      <span>{PRIVACY_NOTE}</span>
    </p>
  )

  if (variant === 'compact') {
    const item = [compactItem, method ? methodText(method, card) : null].filter(Boolean).join(' · ')
    return (
      <details className="group rounded-2xl border border-gray-200 bg-white shadow-card">
        <summary
          className={cx(
            'flex min-h-12 cursor-pointer list-none items-center gap-3 rounded-2xl px-4 [&::-webkit-details-marker]:hidden',
            'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600',
          )}
        >
          <span className="text-[13px] font-medium text-ink-2">{compactLabel}</span>
          <span className="min-w-0 flex-1 truncate text-[13px] text-ink-3">{item}</span>
          {total &&
            (totalValue == null ? (
              <Skeleton className="h-4 w-16" />
            ) : (
              <span className="font-ui-mono text-[13.5px] font-semibold tabular-nums text-ink">{totalValue}</span>
            ))}
          <AdminIcon
            name="chevron"
            className="h-4 w-4 text-ink-3 transition-transform group-open:rotate-180 motion-reduce:transition-none"
          />
        </summary>
        <div className="border-t border-gray-100 px-4 pt-3 pb-4">
          {badge && <div className="mb-3">{badge}</div>}
          {list}
          {totalBlock}
          {privacy}
        </div>
      </details>
    )
  }

  return (
    <aside aria-labelledby={titleId} className="min-w-0 rounded-2xl border border-gray-200 bg-white p-5 shadow-card">
      <div className="mb-3.5 flex items-start justify-between gap-2">
        <h2 id={titleId} className="m-0 font-brand text-[15px] font-semibold text-ink">
          {title}
        </h2>
        {badge}
      </div>
      {list}
      {totalBlock}
      {privacy}
    </aside>
  )
}

export default OrderSummary
