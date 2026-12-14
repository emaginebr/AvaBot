import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import useChat from '../../../hooks/useChat'
import { AgentImageService } from '../../../Services/AgentImageService'
import { AgentService } from '../../../Services/AgentService'
import { useAuthStore } from '../../../stores/useAuthStore'
import type { AgentInfo } from '../../../types/agent'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import AvatarBubble from '../../chat/AvatarBubble'
import ChatPanel from '../../chat/ChatPanel'
import ChatWindow from '../../chat/ChatWindow'
import {
  AVA_PRIMARY,
  AVA_PRIMARY_SOFT,
  DEFAULT_WIDGET_GREETING,
  WIDGET_AVATAR_VARIANT,
  widgetCssVars,
} from '../../../utils/widgetColor'
import AdminIcon from '../AdminIcon'
import QuotaAlert from '../tokens/QuotaAlert'
import { runningLabelFor } from '../mcp/functionLabels'
import Alert from '../ui/Alert'

const WS_URL = import.meta.env.VITE_WS_URL
/** Tempo para o avatar sair antes de a janela subir (mesmo do widget da landing). */
const OPEN_DELAY_MS = 800
/** Status do agente ativo (os demais são suspenso). */
const AGENT_ACTIVE = 1

interface PanelConversationProps {
  agent: AgentInfo
  avatar: string
  title: string
  quota: TokenQuotaInfo | null
  /** A sessão só é aberta na primeira vez que a janela abre (evita sessões vazias em Sessões). */
  started: boolean
  open: boolean
  visible: boolean
  onClose: () => void
  onNewConversation: () => void
  onTurnDone?: () => void
}

/**
 * Uma conversa do canal "panel": a sessão é aberta pela API com o JWT do usuário, sem coleta de
 * nome, email ou telefone. Fica montada com a janela fechada para não perder a conversa.
 */
const PanelConversation = ({
  agent,
  avatar,
  title,
  quota,
  started,
  open,
  visible,
  onClose,
  onNewConversation,
  onTurnDone,
}: PanelConversationProps) => {
  const [wsUrl, setWsUrl] = useState<string | null>(null)
  const [startError, setStartError] = useState<string | null>(null)
  // Feature 029: o WebSocket das sessões do painel exige o JWT de quem abriu a sessão.
  const accessToken = useAuthStore((state) => state.token)
  const { messages, streaming, ready, error, activeFunction, blocked, sendMessage } = useChat(wsUrl, { accessToken })

  useEffect(() => {
    if (!started) return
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
  }, [agent.slug, started])

  // Fim de cada resposta: o saldo do mês muda.
  const wasStreaming = useRef(false)
  useEffect(() => {
    if (wasStreaming.current && !streaming) onTurnDone?.()
    wasStreaming.current = streaming
  }, [streaming, onTurnDone])

  if (!open) return null

  const failure = startError ?? error
  const suspended = agent.status !== AGENT_ACTIVE
  const showQuota = Boolean(quota?.appliesToAgent && quota.status !== 'ok')

  return (
    <ChatPanel
      visible={visible}
      title={title}
      avatar={avatar}
      subtitle="Conversa de teste · canal Painel"
      onClose={onClose}
      actions={
        <button
          type="button"
          onClick={onNewConversation}
          className="flex h-8 w-8 items-center justify-center rounded-full text-white/80 transition-colors hover:bg-white/20 hover:text-white"
          aria-label="Nova conversa"
          title="Nova conversa"
        >
          <AdminIcon name="plus" className="h-[18px] w-[18px]" />
        </button>
      }
    >
      <div className="flex h-full flex-col">
        <div className="flex flex-none flex-col gap-2 px-3 pt-3 empty:hidden">
          {suspended && (
            <Alert tone="warn">Este agente está suspenso: os visitantes não conseguem conversar com ele.</Alert>
          )}
          {showQuota && quota && <QuotaAlert quota={quota} />}
          {failure && (
            <Alert tone="err" live>
              {failure}
            </Alert>
          )}
        </div>

        <div className="relative min-h-0 flex-1">
          {!wsUrl && !startError ? (
            <div role="status" className="absolute inset-0 flex items-center justify-center">
              <span className="sr-only">Iniciando a conversa…</span>
              <div
                className="h-6 w-6 animate-spin rounded-full border-2 border-t-2"
                style={{ borderColor: AVA_PRIMARY_SOFT, borderTopColor: AVA_PRIMARY }}
              />
            </div>
          ) : (
            <div className="absolute inset-0">
              <ChatWindow
                messages={messages}
                streaming={streaming}
                onSendMessage={sendMessage}
                agentName={title}
                agentAvatar={avatar}
                inputDisabled={!ready || Boolean(startError) || blocked}
                activity={activeFunction ? runningLabelFor(activeFunction) : null}
              />
            </div>
          )}
        </div>

        <p className="m-0 flex-none border-t border-gray-100 px-4 py-2 text-[11.5px] text-ink-3">
          As conversas aparecem em{' '}
          <Link to="/admin/sessions" className="font-medium text-ava-700 hover:underline">
            Sessões
          </Link>
          , no canal Painel.
        </p>
      </div>
    </ChatPanel>
  )
}

interface AgentChatWidgetProps {
  agent: AgentInfo
  quota: TokenQuotaInfo | null
  onTurnDone?: () => void
}

/**
 * Chat flutuante do agente ativo no dashboard (feature 027, US5), com a mesma bolha, janela e
 * aparência (cor, estilo do avatar, mensagem e "fechar", feature 039) do widget instalado no site.
 * Fechado pelo "×", some até a página do painel ser recarregada. Montado com `key={agent.agentId}`: trocar de agente fecha a janela e zera a
 * conversa; a bolha do novo agente entra em seguida.
 */
const AgentChatWidget = ({ agent, quota, onTurnDone }: AgentChatWidgetProps) => {
  const [isOpen, setIsOpen] = useState(false)
  const [panelVisible, setPanelVisible] = useState(false)
  const [started, setStarted] = useState(false)
  const [conversation, setConversation] = useState(0)
  const [dismissed, setDismissed] = useState(false)
  const openTimer = useRef<ReturnType<typeof setTimeout> | null>(null)

  useEffect(
    () => () => {
      if (openTimer.current) clearTimeout(openTimer.current)
    },
    [],
  )

  const title = agent.displayName || agent.name
  const avatar = AgentImageService.resolveUrl(agent.imageUrl)

  const handleOpen = () => {
    setIsOpen(true)
    setStarted(true)
    // O avatar sai antes de a janela aparecer.
    openTimer.current = setTimeout(() => setPanelVisible(true), OPEN_DELAY_MS)
  }

  const handleClose = () => {
    if (openTimer.current) clearTimeout(openTimer.current)
    setPanelVisible(false)
    setIsOpen(false)
  }

  const handleDismiss = () => {
    handleClose()
    setDismissed(true)
  }

  if (dismissed) return null

  return (
    <div className="contents" style={widgetCssVars(agent.widgetColor)}>
      <AvatarBubble
        message={agent.widgetGreeting?.trim() || DEFAULT_WIDGET_GREETING}
        onClick={handleOpen}
        isOpen={isOpen}
        avatarSrc={avatar}
        agentName={title}
        variant={WIDGET_AVATAR_VARIANT[agent.widgetAvatarStyle ?? 1]}
        onClose={agent.widgetAllowClose ? handleDismiss : undefined}
        compact
      />
      <PanelConversation
        key={conversation}
        agent={agent}
        avatar={avatar}
        title={title}
        quota={quota}
        started={started}
        open={isOpen}
        visible={panelVisible}
        onClose={handleClose}
        onNewConversation={() => setConversation((c) => c + 1)}
        onTurnDone={onTurnDone}
      />
    </div>
  )
}

export default AgentChatWidget
