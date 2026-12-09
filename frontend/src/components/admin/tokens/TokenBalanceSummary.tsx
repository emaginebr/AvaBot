import { useTokenQuota } from '../../../hooks/useTokenQuota'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import AdminIcon from '../AdminIcon'
import { formatTokenDate, formatTokenDateTime, formatTokens } from '../ai/quotaFormat'
import Alert from '../ui/Alert'
import { Card, CardHeader, CardSection } from '../ui/Card'
import { ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'

const TITLE_ID = 'tokens-saldo-titulo'

interface TokenBalanceSummaryProps {
  agentId: number
}

/** Selo de status: só quando há algo a fazer (e só se o saldo vale para o agente). */
const StatusSeal = ({ quota }: { quota: TokenQuotaInfo }) => {
  if (!quota.appliesToAgent) return null
  if (quota.status === 'exhausted')
    return (
      <StatusBadge
        tone="err"
        icon="alert"
        label="Sem saldo: o agente não responde nos modelos da AvaBot"
        className="mt-2 text-left items-start! whitespace-normal!"
      />
    )
  if (quota.status === 'low') return <StatusBadge tone="warn" label="Saldo baixo" className="mt-2" />
  return null
}

/** Nota única, por prioridade: modelos próprios; depois, plano sem tokens. */
const quotaNote = (quota: TokenQuotaInfo): string | null => {
  if (!quota.appliesToAgent) return 'Este agente usa modelos próprios e não consome estes tokens.'
  if (quota.planPeriodTokens <= 0) return 'Este plano não inclui tokens. Compre tokens ou use modelos próprios.'
  return null
}

const BalanceContent = ({ quota }: { quota: TokenQuotaInfo }) => {
  const exhausted = quota.appliesToAgent && quota.status === 'exhausted'
  const note = quotaNote(quota)
  const planTokens = Math.max(0, quota.planTokens)
  const purchasedTokens = Math.max(0, quota.purchasedTokens)

  return (
    <>
      <p className="m-0 flex flex-wrap items-baseline gap-x-2">
        <strong
          className={cx(
            'font-brand text-[34px] leading-none font-semibold tracking-[-0.02em] tabular-nums',
            exhausted ? 'text-err' : 'text-ink',
          )}
        >
          {formatTokens(Math.max(0, quota.availableTokens))}
        </strong>
        <span className="text-[14px] text-ink-3">tokens disponíveis</span>
      </p>
      <StatusSeal quota={quota} />

      {/* Composição: decorativa, os números abaixo dizem o mesmo. */}
      {quota.availableTokens > 0 && (
        <div aria-hidden="true" className="mt-4 flex h-2 overflow-hidden rounded-full bg-gray-100">
          <span className="bg-ava-600" style={{ flexGrow: planTokens }} />
          <span className="bg-ava-300" style={{ flexGrow: purchasedTokens }} />
        </div>
      )}

      <dl className="m-0 mt-3 grid grid-cols-2 gap-2.5">
        <div className="rounded-xl border border-gray-200 px-3 py-2.5">
          <dt className="flex items-center gap-1.5 text-[12px] text-ink-3">
            <span aria-hidden="true" className="h-2 w-2 rounded-[3px] bg-ava-600" />
            Do plano
          </dt>
          <dd className="m-0 mt-0.5 font-ui-mono text-[15px] font-semibold tabular-nums text-ink">{formatTokens(planTokens)}</dd>
        </div>
        <div className="rounded-xl border border-gray-200 px-3 py-2.5">
          <dt className="flex items-center gap-1.5 text-[12px] text-ink-3">
            <span aria-hidden="true" className="h-2 w-2 rounded-[3px] bg-ava-300" />
            Comprados
          </dt>
          <dd className="m-0 mt-0.5 font-ui-mono text-[15px] font-semibold tabular-nums text-ink">
            {formatTokens(purchasedTokens)}
          </dd>
        </div>
      </dl>

      {(quota.nextExpiration || quota.nextPlanCredit) && (
        <ul className="m-0 mt-3 flex list-none flex-col gap-1.5 p-0 text-[13px] text-ink-2">
          {quota.nextExpiration && (
            <li className="flex items-start gap-2">
              <AdminIcon name="clock" className="mt-0.5 h-4 w-4 text-ink-3" />
              <span>
                Próxima expiração: <b className="font-semibold text-ink">{formatTokens(quota.nextExpiration.tokens)}</b> em{' '}
                <span className="font-ui-mono tabular-nums">{formatTokenDateTime(quota.nextExpiration.expiresAt)}</span>
              </span>
            </li>
          )}
          {quota.nextPlanCredit && (
            <li className="flex items-start gap-2">
              <AdminIcon name="refresh" className="mt-0.5 h-4 w-4 text-ink-3" />
              <span>
                Próximo crédito do plano: <b className="font-semibold text-ink">{formatTokens(quota.nextPlanCredit.tokens)}</b> em{' '}
                <span className="font-ui-mono tabular-nums">{formatTokenDate(quota.nextPlanCredit.startsAt)}</span>
              </span>
            </li>
          )}
        </ul>
      )}

      {note && (
        <Alert tone="info" className="mt-3">
          {note}
        </Alert>
      )}

      <CardSection>
        <p className="m-0 flex flex-wrap gap-x-4 gap-y-1 text-[12.5px] text-ink-2">
          <span>
            Consumo neste mês: <b className="font-semibold text-ink tabular-nums">{formatTokens(quota.monthUsedTokens)}</b>
          </span>
          {quota.blockedMessages > 0 && (
            <span>
              Mensagens bloqueadas: <b className="font-semibold text-err tabular-nums">{formatTokens(quota.blockedMessages)}</b>
            </span>
          )}
        </p>
      </CardSection>
    </>
  )
}

/**
 * Saldo de tokens do agente (feature 033, design/spec.md §2.2): disponível, composição (plano e
 * comprados), próxima expiração, próximo crédito do plano anual, notas e consumo do mês. Sem barra
 * de progresso: o saldo é soma de lotes com validades diferentes.
 */
const TokenBalanceSummary = ({ agentId }: TokenBalanceSummaryProps) => {
  const { data, loading, error, reload } = useTokenQuota(agentId)

  return (
    <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
      <CardHeader titleId={TITLE_ID} icon="database" title="Saldo de tokens" />
      {loading ? (
        <LoadingState label="Carregando saldo…" rows={3} />
      ) : !data ? (
        <ErrorState title="Não foi possível carregar o saldo." description={error ?? undefined} onRetry={reload} />
      ) : (
        <BalanceContent quota={data} />
      )}
    </Card>
  )
}

export default TokenBalanceSummary
