import { useState } from 'react'
import { useTokenQuota } from '../../../hooks/useTokenQuota'
import { useAgentStore } from '../../../stores/useAgentStore'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import AgentChatWidget from '../dashboard/AgentChatWidget'

/** Disparado ao fim de cada resposta do chat: as páginas que mostram saldo/consumo recarregam. */
export const AGENT_CHAT_TURN_EVENT = 'avabot:agent-chat-turn'

/**
 * Chat flutuante do agente selecionado em todas as páginas do painel (canto inferior direito).
 * Trocar de agente remonta o widget: janela fechada, conversa zerada, avatar e nome novos.
 */
const AdminAgentChat = () => {
  const agent = useAgentStore((state) => state.selectedAgent)
  const tokenQuota = useTokenQuota(agent?.agentId ?? null)

  // Na recarga após cada resposta o hook volta a "carregando": mantém o último saldo do agente.
  const [lastQuota, setLastQuota] = useState<{ agentId: number; data: TokenQuotaInfo } | null>(null)
  if (agent && tokenQuota.data && lastQuota?.data !== tokenQuota.data) {
    setLastQuota({ agentId: agent.agentId, data: tokenQuota.data })
  }
  const quota = tokenQuota.data ?? (lastQuota && lastQuota.agentId === agent?.agentId ? lastQuota.data : null)

  if (!agent) return null

  const handleTurnDone = () => {
    tokenQuota.reload()
    window.dispatchEvent(new Event(AGENT_CHAT_TURN_EVENT))
  }

  return <AgentChatWidget key={agent.agentId} agent={agent} quota={quota} onTurnDone={handleTurnDone} />
}

export default AdminAgentChat
