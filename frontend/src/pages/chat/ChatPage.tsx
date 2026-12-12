import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { AgentImageService } from '../../Services/AgentImageService'
import { AgentService } from '../../Services/AgentService'
import type { AgentChatConfigInfo } from '../../types/agent'
import useChat from '../../hooks/useChat'
import ChatWindow from '../../components/chat/ChatWindow'
import NotFoundPage from '../../components/common/NotFoundPage'
import UnavailablePage from '../../components/common/UnavailablePage'
import { AVA_ON_PRIMARY, AVA_PRIMARY, AVA_PRIMARY_SOFT, widgetCssVars } from '../../utils/widgetColor'

const WS_URL = import.meta.env.VITE_WS_URL

const ChatPage = () => {
  const { slug } = useParams<{ slug: string }>()
  const [config, setConfig] = useState<AgentChatConfigInfo | null>(null)
  const [status, setStatus] = useState<'loading' | 'ok' | 'not_found' | 'unavailable'>('loading')
  const [wsUrl, setWsUrl] = useState<string | null>(null)

  const { messages, streaming, ready, error, sendMessage } = useChat(wsUrl)

  useEffect(() => {
    if (!slug) return
    AgentService.getChatConfig(slug).then(result => {
      if (result.sucesso && result.dados) {
        setConfig(result.dados)
        setStatus('ok')
        setWsUrl(`${WS_URL}/ws/chat/${slug}`)
      } else if (result.mensagem?.includes('indisponivel')) {
        setStatus('unavailable')
      } else {
        setStatus('not_found')
      }
    }).catch(() => setStatus('not_found'))
  }, [slug])

  if (status === 'loading') return <div className="flex items-center justify-center min-h-screen"><p>Carregando...</p></div>
  if (status === 'not_found') return <NotFoundPage />
  if (status === 'unavailable') return <UnavailablePage />

  // Nome e imagem efetivos (feature 028): no plano sem personalização, "Ava" e a imagem padrão.
  const displayName = config?.displayName ?? config?.name
  const avatar = AgentImageService.resolveUrl(config?.imageUrl)

  return (
    <div className="flex flex-col h-screen bg-white" style={widgetCssVars(config?.color)}>
      {/* Feature 039: cabeçalho na cor do agente (sem estilo de avatar nem fechar). */}
      <div className="flex items-center gap-3 px-4 py-3" style={{ backgroundColor: AVA_PRIMARY, color: AVA_ON_PRIMARY }}>
        <img src={avatar} alt="" className="h-10 w-10 shrink-0 rounded-full bg-white/20 object-cover" />
        <div className="min-w-0">
          <h1 className="text-lg font-semibold">{displayName}</h1>
          {config?.description && <p className="text-sm opacity-80">{config.description}</p>}
        </div>
      </div>

      <div className="flex-1 flex flex-col">
        {error && (
          <div className="m-4 p-3 bg-red-100 text-red-700 rounded-md text-sm">{error}</div>
        )}

        {!ready ? (
          <div className="flex-1 flex items-center justify-center">
            <div
              className="h-6 w-6 animate-spin rounded-full border-2"
              style={{ borderColor: AVA_PRIMARY_SOFT, borderTopColor: AVA_PRIMARY }}
            />
          </div>
        ) : (
          <ChatWindow
            messages={messages}
            streaming={streaming}
            onSendMessage={sendMessage}
            agentName={displayName ?? undefined}
            agentAvatar={avatar}
          />
        )}
      </div>
    </div>
  )
}

export default ChatPage
