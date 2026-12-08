import { useAgentPurchases } from '../../../hooks/usePurchases'
import { ButtonLink } from '../ui/Button'
import { Card, CardHeader } from '../ui/Card'
import PurchaseHistoryTable from './PurchaseHistoryTable'

interface PurchaseHistoryCardProps {
  agentId: number
}

/** Cartão "Histórico de compras" da página de plano: compras só deste agente. */
const PurchaseHistoryCard = ({ agentId }: PurchaseHistoryCardProps) => {
  const purchases = useAgentPurchases(agentId)

  return (
    // id: âncora do "Ver histórico de compras" do checkout (/admin/plan#plano-historico).
    <Card as="section" id="plano-historico" aria-labelledby="plano-compras-titulo">
      <CardHeader
        titleId="plano-compras-titulo"
        icon="clock"
        title="Histórico de compras"
        subtitle="Trocas de plano e tokens avulsos deste agente."
        actions={
          <ButtonLink to="/admin/purchases" size="sm" variant="ghost" icon="arrow">
            Ver todas as compras
          </ButtonLink>
        }
      />
      <PurchaseHistoryTable purchases={purchases} caption="Histórico de compras do agente" />
    </Card>
  )
}

export default PurchaseHistoryCard
