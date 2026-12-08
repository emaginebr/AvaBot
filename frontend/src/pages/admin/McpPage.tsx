import { useState } from 'react'
import { useAgentStore } from '../../stores/useAgentStore'
import { AgentMcpTokenService } from '../../Services/AgentMcpTokenService'
import McpConnectCard from '../../components/admin/mcp/McpConnectCard'
import McpTokensCard from '../../components/admin/mcp/McpTokensCard'
import McpUsageLogCard from '../../components/admin/mcp/McpUsageLogCard'
import PlanLock from '../../components/admin/plans/PlanLock'
import { agentHasFeature } from '../../components/admin/plans/planFormat'
import PageHeader from '../../components/admin/ui/PageHeader'
import { NoAgentState } from '../../components/admin/ui/States'
import type { AgentInfo } from '../../types/agent'

const TITLE = 'MCP'
const DESCRIPTION = 'Conecte assistentes de IA a este agente com tokens próprios e acompanhe o que eles fazem.'

// Montado com key={agentId}: trocar de agente descarta o token recém-criado e o endereço.
const McpContent = ({ agent }: { agent: AgentInfo }) => {
  const [serverUrl, setServerUrl] = useState(() => AgentMcpTokenService.getServerUrl())

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={agent.name} title={TITLE} description={DESCRIPTION} />
      <McpConnectCard serverUrl={serverUrl} />
      <McpTokensCard agentId={agent.agentId} onServerUrl={setServerUrl} />
      <McpUsageLogCard agentId={agent.agentId} />
    </div>
  )
}

/** Página MCP do agente selecionado (feature 029, contracts/ui.md). */
const McpPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={TITLE} description={DESCRIPTION} />
        <NoAgentState purpose="conectar assistentes pelo MCP" />
      </div>
    )
  }

  if (!agentHasFeature(selectedAgent, 'mcp')) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader agentName={selectedAgent.name} title={TITLE} description={DESCRIPTION} />
        <PlanLock agent={selectedAgent} feature="mcp" />
      </div>
    )
  }

  return <McpContent key={selectedAgent.agentId} agent={selectedAgent} />
}

export default McpPage
