import TokenPacksCard from '../../components/admin/plans/TokenPacksCard'
import { Link } from 'react-router-dom'
import TokenBalanceSummary from '../../components/admin/tokens/TokenBalanceSummary'
import TokenLotsTable from '../../components/admin/tokens/TokenLotsTable'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import PageHeader from '../../components/admin/ui/PageHeader'
import { NoAgentState } from '../../components/admin/ui/States'
import { useTokenLots } from '../../hooks/useTokenLots'
import { useAgentStore } from '../../stores/useAgentStore'

const TITLE = 'Tokens de IA'
const DESCRIPTION = 'Saldo, validade e compra de tokens dos modelos da AvaBot.'

/** Cartão "Tokens recebidos" com a tabela de lotes. */
const TokenLotsCard = ({ agentId }: { agentId: number }) => {
  const lots = useTokenLots(agentId)

  return (
    <Card as="section" aria-labelledby="tokens-lotes-titulo" className="min-w-0">
      <CardHeader
        titleId="tokens-lotes-titulo"
        icon="clock"
        title="Tokens recebidos"
        subtitle="Cada lote vale até a data de expiração. O consumo usa primeiro o lote que expira antes."
      />
      <TokenLotsTable lots={lots} />
    </Card>
  )
}

/**
 * "Tokens de IA" (feature 033, design/spec.md §2): saldo (lotes com validade), compra de pacotes
 * (só o dono) e a tabela de lotes. Remontada (key) a cada troca de agente.
 */
const AiTokensPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={TITLE} description={DESCRIPTION} />
        <NoAgentState purpose="ver o saldo e comprar tokens" />
      </div>
    )
  }

  const agentId = selectedAgent.agentId

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent.name} title={TITLE} description={DESCRIPTION} />
      <div key={agentId} className="flex flex-col gap-5">
        <div className="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] xl:items-start">
          <TokenBalanceSummary agentId={agentId} />
          <TokenPacksCard agentId={agentId} origin="tokens" showRecent={false} />
        </div>
        <p className="m-0 text-[13.5px] text-ink-2">
          O teto diário e os limites do atendimento ficam em{' '}
          <Link to="/admin/security" className="font-medium text-ava-700 underline underline-offset-2 hover:text-ava-900">
            Segurança
          </Link>
          .
        </p>
        <TokenLotsCard agentId={agentId} />
      </div>
    </div>
  )
}

export default AiTokensPage
