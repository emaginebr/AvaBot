import type { TokenQuotaInfo } from '../../../types/aiConfig'
import Alert from '../ui/Alert'
import { Card, CardHeader } from '../ui/Card'
import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import { formatRenewal, formatTokens, usedPercent } from './quotaFormat'

interface QuotaBarProps {
  quota: TokenQuotaInfo
  /** Versão compacta para o dashboard. */
  compact?: boolean
}

/** Barra e números do saldo do mês (feature 027, contracts/ui.md). */
export const QuotaBar = ({ quota, compact = false }: QuotaBarProps) => {
  const percent = usedPercent(quota)
  const barTone =
    quota.status === 'exhausted' ? 'bg-err' : quota.status === 'low' ? 'bg-warn' : 'bg-ava-600'

  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <span className={cx('font-brand font-semibold text-ink', compact ? 'text-[15px]' : 'text-[18px]')}>
          {formatTokens(quota.usedTokens)}{' '}
          <span className="text-[13px] font-normal text-ink-3">de {formatTokens(quota.quotaTokens)} tokens</span>
        </span>
        <span className="text-[12.5px] text-ink-3">Renova em {formatRenewal(quota.renewsAt)}</span>
      </div>
      <div
        role="progressbar"
        aria-label="Tokens usados no mês"
        aria-valuemin={0}
        aria-valuemax={quota.quotaTokens}
        aria-valuenow={Math.min(quota.usedTokens, quota.quotaTokens)}
        aria-valuetext={`${formatTokens(quota.usedTokens)} de ${formatTokens(quota.quotaTokens)} tokens (${percent}%)`}
        className="h-2.5 w-full overflow-hidden rounded-full bg-gray-100"
      >
        <div className={cx('h-full rounded-full transition-[width] motion-reduce:transition-none', barTone)} style={{ width: `${percent}%` }} />
      </div>
      <div className="flex flex-wrap gap-x-4 gap-y-1 text-[12.5px] text-ink-2">
        <span>
          Saldo: <b className="font-semibold text-ink">{formatTokens(quota.remainingTokens)}</b>
        </span>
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
        Saldo esgotado: o agente está respondendo "Sistema não disponível" até a renovação.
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
      title="Saldo de tokens do mês"
      subtitle="Cota mensal dos modelos da AvaBot. Cada resposta debita os tokens de entrada e saída."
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
