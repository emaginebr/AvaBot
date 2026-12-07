import { useAgentStore } from '../../../stores/useAgentStore'
import type { AgentInfo } from '../../../types/agent'
import AdminIcon from '../AdminIcon'
import { ButtonLink } from '../ui/Button'
import { CardSection } from '../ui/Card'
import { cx } from '../ui/cx'
import { agentHasFeature } from './planFormat'

interface AgentColumnProps {
  title: string
  agents: AgentInfo[]
  locked: boolean
  empty: string
}

const AgentColumn = ({ title, agents, locked, empty }: AgentColumnProps) => (
  <section aria-label={title} className="flex min-w-0 flex-col gap-2">
    <h3 className="m-0 flex items-center gap-1.5 text-[13px] font-semibold text-ink">
      <AdminIcon name={locked ? 'lock' : 'check'} className={cx('h-3.5 w-3.5', locked ? 'text-ink-3' : 'text-ok')} />
      {title}
      <span className="font-normal text-ink-3">({agents.length})</span>
    </h3>
    {agents.length === 0 ? (
      <p className="m-0 rounded-lg border border-dashed border-gray-200 px-3 py-2.5 text-[12.5px] text-ink-3">{empty}</p>
    ) : (
      <ul className="m-0 flex list-none flex-col gap-1.5 p-0">
        {agents.map((agent) => (
          <li
            key={agent.agentId}
            className={cx(
              'flex min-w-0 items-center justify-between gap-2 rounded-lg border px-3 py-2 text-[13px]',
              locked ? 'border-gray-200 bg-gray-50 text-ink-2' : 'border-gray-200 bg-white text-ink',
            )}
          >
            <span className="min-w-0 truncate font-medium">{agent.name}</span>
            <span className="flex-none rounded-full bg-ava-50 px-2 py-[2px] text-[11.5px] font-medium text-ava-700">
              {agent.planName || agent.planKey || '—'}
            </span>
          </li>
        ))}
      </ul>
    )}
  </section>
)

/**
 * Na seção de chaves MCP (por usuário): quais agentes o MCP pode operar e quais estão fora do
 * plano (feature 028). Os dados vêm de `AgentInfo.features`.
 */
const McpAgentPlanList = () => {
  const agents = useAgentStore((state) => state.agents)
  const allowed = agents.filter((agent) => agentHasFeature(agent, 'mcp'))
  const blocked = agents.filter((agent) => !agentHasFeature(agent, 'mcp'))
  const ownsBlocked = blocked.some((agent) => agent.isOwner)

  if (agents.length === 0) return null

  return (
    <CardSection className="flex flex-col gap-3">
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <AgentColumn title="Agentes que o MCP pode operar" agents={allowed} locked={false} empty="Nenhum agente com MCP no plano." />
        <AgentColumn title="Fora do plano" agents={blocked} locked empty="Todos os agentes incluem o MCP." />
      </div>
      {blocked.length > 0 && (
        <div className="flex flex-wrap items-center justify-between gap-2.5 text-[12.5px] text-ink-3">
          <span>
            O MCP não opera agentes cujo plano não o inclui.
            {ownsBlocked ? ' Selecione o agente e troque o plano para liberar.' : ' Peça ao dono do agente para trocar o plano.'}
          </span>
          {ownsBlocked && (
            <ButtonLink to="/admin/plan" size="sm" icon="card">
              Trocar plano
            </ButtonLink>
          )}
        </div>
      )}
    </CardSection>
  )
}

export default McpAgentPlanList
