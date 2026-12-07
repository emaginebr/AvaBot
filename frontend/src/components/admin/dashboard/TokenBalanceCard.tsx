import type { AgentInfo } from '../../../types/agent'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import { QuotaAlert, QuotaBar } from '../ai/QuotaCard'
import Skeleton from '../ui/Skeleton'
import DashboardCard from './DashboardCard'
import EmptyState from './EmptyState'

interface TokenBalanceCardProps {
  agent: AgentInfo | null
  quota: TokenQuotaInfo | null
  loading: boolean
  error: string | null
}

/**
 * Saldo de tokens do agente ativo (feature 027). O chat do agente saiu deste cartão e virou o
 * widget flutuante do dashboard (`AgentChatWidget`).
 */
const TokenBalanceCard = ({ agent, quota, loading, error }: TokenBalanceCardProps) => (
  <DashboardCard
    title="Saldo de tokens"
    subtitle={agent ? `Agente: ${agent.displayName || agent.name}` : 'Nenhum agente ativo'}
    action={agent ? { to: '/admin/ai-models', label: 'Modelos de IA' } : undefined}
  >
    {!agent ? (
      <EmptyState>Selecione um agente no menu lateral para ver o saldo de tokens.</EmptyState>
    ) : loading && !quota ? (
      <div role="status" className="flex flex-col gap-2">
        <span className="sr-only">Carregando o saldo…</span>
        <Skeleton className="h-5 w-56" />
        <Skeleton className="h-2.5 w-full" />
      </div>
    ) : !quota ? (
      <EmptyState>{error ?? 'Não foi possível carregar o saldo de tokens.'}</EmptyState>
    ) : !quota.appliesToAgent ? (
      <EmptyState>Este agente usa um modelo próprio: o consumo não desconta do saldo de tokens.</EmptyState>
    ) : (
      <div className="flex flex-col gap-2">
        <QuotaBar quota={quota} compact />
        <QuotaAlert quota={quota} />
      </div>
    )}
  </DashboardCard>
)

export default TokenBalanceCard
