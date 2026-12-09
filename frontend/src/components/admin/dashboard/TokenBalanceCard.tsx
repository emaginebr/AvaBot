import type { AgentInfo } from '../../../types/agent'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import { formatTokenDateTime, formatTokens } from '../ai/quotaFormat'
import Skeleton from '../ui/Skeleton'
import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import DashboardCard from './DashboardCard'
import EmptyState from './EmptyState'

interface TokenBalanceCardProps {
  agent: AgentInfo | null
  quota: TokenQuotaInfo | null
  loading: boolean
  error: string | null
}

/**
 * Saldo de tokens do agente ativo (features 027 e 033): tokens disponíveis (soma dos lotes ativos)
 * e a próxima expiração. Os detalhes e a compra ficam em "Tokens de IA".
 */
const TokenBalanceCard = ({ agent, quota, loading, error }: TokenBalanceCardProps) => {
  const exhausted = quota?.status === 'exhausted'

  return (
    <DashboardCard
      title="Saldo de tokens"
      subtitle={agent ? `Agente: ${agent.displayName || agent.name}` : 'Nenhum agente ativo'}
      action={agent ? { to: '/admin/tokens', label: 'Ver tokens' } : undefined}
    >
      {!agent ? (
        <EmptyState>Selecione um agente no menu lateral para ver o saldo de tokens.</EmptyState>
      ) : loading && !quota ? (
        <div role="status" className="flex flex-col gap-2">
          <span className="sr-only">Carregando o saldo…</span>
          <Skeleton className="h-5 w-56" />
          <Skeleton className="h-4 w-44" />
        </div>
      ) : !quota ? (
        <EmptyState>{error ?? 'Não foi possível carregar o saldo de tokens.'}</EmptyState>
      ) : !quota.appliesToAgent ? (
        <EmptyState>Este agente usa um modelo próprio: o consumo não desconta do saldo de tokens.</EmptyState>
      ) : (
        <div className="flex flex-col gap-2">
          <p className="m-0 flex flex-wrap items-baseline gap-x-2">
            <strong
              className={cx(
                'font-brand text-[22px] leading-none font-semibold tracking-[-0.02em] tabular-nums',
                exhausted ? 'text-err' : 'text-ink',
              )}
            >
              {formatTokens(Math.max(0, quota.availableTokens))}
            </strong>
            <span className="text-[13px] text-ink-3">tokens disponíveis</span>
          </p>
          {exhausted ? (
            <StatusBadge
              tone="err"
              icon="alert"
              label="Sem saldo: o agente não responde nos modelos da AvaBot"
              className="self-start text-left items-start! whitespace-normal!"
            />
          ) : (
            quota.status === 'low' && <StatusBadge tone="warn" label="Saldo baixo" className="self-start" />
          )}
          {quota.nextExpiration && (
            <p className="m-0 text-[12.5px] text-ink-2">
              Próxima expiração: <b className="font-semibold text-ink">{formatTokens(quota.nextExpiration.tokens)}</b> em{' '}
              <span className="font-ui-mono tabular-nums">{formatTokenDateTime(quota.nextExpiration.expiresAt)}</span>
            </p>
          )}
        </div>
      )}
    </DashboardCard>
  )
}

export default TokenBalanceCard
