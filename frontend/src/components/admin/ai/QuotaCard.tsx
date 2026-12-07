import type { TokenQuotaInfo } from '../../../types/aiConfig'
import Alert from '../ui/Alert'
import { Card, CardHeader } from '../ui/Card'
import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import { formatRenewal, formatTokens, monthlyOf, usedPercent } from './quotaFormat'

interface QuotaBarProps {
  quota: TokenQuotaInfo
  /** Versão compacta para o dashboard. */
  compact?: boolean
}

/**
 * Barra e números do saldo (feature 027). Na 028 o saldo se divide em tokens do plano (a barra,
 * só do mensal) e tokens avulsos, que não vencem na virada do mês.
 */
export const QuotaBar = ({ quota, compact = false }: QuotaBarProps) => {
  const monthly = monthlyOf(quota)
  const percent = usedPercent(quota)
  const hasMonthly = monthly.quota > 0
  const barTone =
    quota.status === 'exhausted' ? 'bg-err' : quota.status === 'low' ? 'bg-warn' : 'bg-ava-600'

  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <span className={cx('font-brand font-semibold text-ink', compact ? 'text-[15px]' : 'text-[18px]')}>
          {formatTokens(quota.remainingTokens)}{' '}
          <span className="text-[13px] font-normal text-ink-3">tokens disponíveis</span>
        </span>
        <span className="text-[12.5px] text-ink-3">Renova em {formatRenewal(quota.renewsAt)}</span>
      </div>
      {hasMonthly && (
        <div
          role="progressbar"
          aria-label="Tokens do plano usados no mês"
          aria-valuemin={0}
          aria-valuemax={monthly.quota}
          aria-valuenow={Math.min(monthly.used, monthly.quota)}
          aria-valuetext={`${formatTokens(monthly.used)} de ${formatTokens(monthly.quota)} tokens do plano (${percent}%)`}
          className="h-2.5 w-full overflow-hidden rounded-full bg-gray-100"
        >
          <div className={cx('h-full rounded-full transition-[width] motion-reduce:transition-none', barTone)} style={{ width: `${percent}%` }} />
        </div>
      )}
      <div className="flex flex-wrap gap-x-4 gap-y-1 text-[12.5px] text-ink-2">
        <span>
          Tokens do plano:{' '}
          {hasMonthly ? (
            <>
              <b className="font-semibold text-ink">{formatTokens(monthly.remaining)}</b> de {formatTokens(monthly.quota)} restantes
            </>
          ) : (
            <b className="font-semibold text-ink">sem tokens incluídos</b>
          )}
        </span>
        {quota.extraTokens !== undefined && (
          <span>
            Tokens avulsos: <b className="font-semibold text-ink">{formatTokens(Math.max(0, quota.extraTokens))}</b>
          </span>
        )}
        {quota.blockedMessages > 0 && (
          <span>
            Mensagens bloqueadas: <b className="font-semibold text-ink">{formatTokens(quota.blockedMessages)}</b>
          </span>
        )}
      </div>
    </div>
  )
}

export const QuotaAlert = ({ quota }: { quota: TokenQuotaInfo }) => {
  if (quota.status === 'exhausted')
    return (
      <Alert tone="err">
        Saldo esgotado: o agente está respondendo "Sistema não disponível". Adicione tokens avulsos ou aguarde a renovação
        do plano.
      </Alert>
    )
  if (quota.status === 'low')
    return <Alert tone="warn">Saldo baixo: menos de 10% da cota do mês.</Alert>
  return null
}

const QuotaCard = ({ quota }: { quota: TokenQuotaInfo }) => (
  <Card aria-labelledby="ia-saldo-titulo">
    <CardHeader
      titleId="ia-saldo-titulo"
      icon="clock"
      title="Saldo de tokens"
      subtitle="Tokens do plano (renovam todo mês) e tokens avulsos (não vencem). Cada resposta debita primeiro os do plano."
      actions={
        quota.status === 'exhausted' ? (
          <StatusBadge tone="err" label="Esgotado" />
        ) : quota.status === 'low' ? (
          <StatusBadge tone="warn" label="Saldo baixo" />
        ) : (
          <StatusBadge tone="ok" label="Disponível" />
        )
      }
    />
    <div className="flex flex-col gap-3">
      <QuotaBar quota={quota} />
      <QuotaAlert quota={quota} />
    </div>
  </Card>
)

export default QuotaCard
