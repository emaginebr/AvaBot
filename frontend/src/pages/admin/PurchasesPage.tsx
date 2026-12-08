import type { ChangeEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import PurchaseHistoryTable from '../../components/admin/plans/PurchaseHistoryTable'
import { Card } from '../../components/admin/ui/Card'
import Field from '../../components/admin/ui/Field'
import { Select } from '../../components/admin/ui/Input'
import PageHeader from '../../components/admin/ui/PageHeader'
import { usePurchases } from '../../hooks/usePurchases'
import { useAgentStore } from '../../stores/useAgentStore'

const AGENT_PARAM = 'agentId'

/** `?agentId=` válido (inteiro positivo) ou null para "Todos os agentes". */
const parseAgentId = (value: string | null): number | null => {
  if (!value || !/^\d+$/.test(value)) return null
  const id = Number(value)
  return id > 0 ? id : null
}

/** Compras (trocas de plano e tokens avulsos) de todos os agentes do usuário. */
const PurchasesPage = () => {
  const [searchParams, setSearchParams] = useSearchParams()
  const agents = useAgentStore((state) => state.agents)
  const agentId = parseAgentId(searchParams.get(AGENT_PARAM))
  const purchases = usePurchases(agentId)

  const handleAgentChange = (event: ChangeEvent<HTMLSelectElement>) => {
    const next = new URLSearchParams(searchParams)
    if (event.target.value) next.set(AGENT_PARAM, event.target.value)
    else next.delete(AGENT_PARAM)
    setSearchParams(next, { replace: true })
  }

  // O filtro da URL pode apontar para um agente fora da lista (a API devolve a lista vazia).
  const filterInList = agentId == null || agents.some((agent) => agent.agentId === agentId)

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Compras" description="Trocas de plano e tokens avulsos de todos os seus agentes." />

      <Card as="section" aria-label="Histórico de compras">
        <div className="mb-4 max-w-[320px]">
          <Field id="compras-agente" label="Agente">
            <Select value={agentId != null ? String(agentId) : ''} onChange={handleAgentChange}>
              <option value="">Todos os agentes</option>
              {!filterInList && <option value={String(agentId)}>{`Agente #${agentId}`}</option>}
              {agents.map((agent) => (
                <option key={agent.agentId} value={String(agent.agentId)}>
                  {agent.name}
                </option>
              ))}
            </Select>
          </Field>
        </div>
        <PurchaseHistoryTable purchases={purchases} showAgent caption="Histórico de compras da conta" />
      </Card>
    </div>
  )
}

export default PurchasesPage
