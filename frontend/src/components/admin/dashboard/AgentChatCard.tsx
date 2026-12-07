import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import useChat from '../../../hooks/useChat'
import { AgentImageService } from '../../../Services/AgentImageService'
import { AgentService } from '../../../Services/AgentService'
import type { AgentInfo } from '../../../types/agent'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import ChatWindow from '../../chat/ChatWindow'
import { QuotaAlert, QuotaBar } from '../ai/QuotaCard'
import Button from '../ui/Button'
import Skeleton from '../ui/Skeleton'
import DashboardCard from './DashboardCard'

const WS_URL = import.meta.env.VITE_WS_URL

interface PanelChatProps {
  agent: AgentInfo
  onTurnDone?: () => void
}

/** Uma conversa do canal "panel": a sessão é aberta pela API com o JWT do usuário. */
const PanelChat = ({ agent, onTurnDone }: PanelChatProps) => {
  const [wsUrl, setWsUrl] = useState<string | null>(null)
  const [startError, setStartError] = useState<string | null>(null)
  const { messages, streaming, ready, error, sendMessage } = useChat(wsUrl)

  useEffect(() => {
    let alive = true
    AgentService.startPanelSession(agent.slug)
      .then((result) => {
        if (!alive) return
        if (result.sucesso && result.dados) {
          setWsUrl(`${WS_URL}/ws/chat/${agent.slug}?sessionId=${result.dados.chatSessionId}&channel=panel`)
        } else {
          setStartError(result.mensagem || 'Não foi possível iniciar a conversa.')
        }
      })
      .catch(() => {
        if (alive) setStartError('Não foi possível iniciar a conversa.')
      })
    return () => {
      alive = false
    }
  }, [agent.slug])

  // Fim de cada resposta: o saldo do mês muda.
  const [wasStreaming, setWasStreaming] = useState(false)
  if (streaming !== wasStreaming) {
    setWasStreaming(streaming)
    if (!streaming) onTurnDone?.()
  }

  const failure = startError ?? error
  return (
    <div className="flex flex-col gap-2">
      <div className="h-[420px] overflow-hidden rounded-xl border border-gray-200 bg-gray-50/40">
        {!wsUrl && !startError ? (
          <div role="status" className="flex flex-col gap-3 p-4">
            <span className="sr-only">Iniciando a conversa…</span>
            <Skeleton className="h-10 w-2/3" />
            <Skeleton className="ml-auto h-10 w-1/2" />
          </div>
        ) : (
          <ChatWindow
            messages={messages}
            streaming={streaming}
            onSendMessage={sendMessage}
            agentName={agent.displayName ?? agent.name}
            agentAvatar={AgentImageService.resolveUrl(agent.imageUrl)}
            inputDisabled={!ready || Boolean(startError)}
          />
        )}
      </div>
      {failure && (
        <p role="alert" className="m-0 text-[12.5px] text-err">
          {failure}
        </p>
      )}
    </div>
  )
}

interface AgentChatCardProps {
  agent: AgentInfo | null
  quota: TokenQuotaInfo | null
  onTurnDone?: () => void
}

/** Chat do agente ativo no dashboard (feature 027, US5), com o saldo do mês. */
const AgentChatCard = ({ agent, quota, onTurnDone }: AgentChatCardProps) => {
  const [conversation, setConversation] = useState(0)

  return (
    <DashboardCard
      title="Conversar com o agente"
      subtitle={
        agent
          ? `Agente: ${agent.displayName ?? agent.name} · as conversas aparecem em Sessões, no canal Painel`
          : 'Nenhum agente ativo'
      }
      action={agent ? { to: '/admin/ai-models', label: 'Modelos de IA' } : undefined}
    >
      {!agent ? (
        <p className="m-0 text-[13px] text-ink-3">Selecione um agente no menu lateral para conversar com ele.</p>
      ) : (
        <div className="flex flex-col gap-4">
          {quota?.appliesToAgent && (
            <div className="flex flex-col gap-2">
              <QuotaBar quota={quota} compact />
              <QuotaAlert quota={quota} />
            </div>
          )}
          <PanelChat key={`${agent.agentId}|${conversation}`} agent={agent} onTurnDone={onTurnDone} />
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Link to="/admin/sessions" className="text-[12.5px] text-ava-700 hover:underline">
              Ver conversas
            </Link>
            <Button size="sm" icon="plus" onClick={() => setConversation((c) => c + 1)}>
              Nova conversa
            </Button>
          </div>
        </div>
      )}
    </DashboardCard>
  )
}

export default AgentChatCard
