import { useEffect, useState } from 'react'
import { AgentImageService } from '../../Services/AgentImageService'
import { AgentService } from '../../Services/AgentService'
import type { AgentChatConfigInfo } from '../../types/agent'
import useChatWidget from '../../hooks/useChatWidget'
import ChatBubble from './ChatBubble'
import ChatPanel from './ChatPanel'
import ChatWindow from './ChatWindow'

interface BubbleProps {
  message: string
  onClick: () => void
  isOpen: boolean
  color?: string
  /** Nome efetivo do agente (feature 028). */
  agentName?: string
  /** Imagem efetiva do agente, já resolvida (feature 028). */
  imageSrc?: string
}

interface ChatWidgetProps {
  slug: string
  greeting: string
  color?: string
  agentAvatar?: string
  renderBubble?: (props: BubbleProps) => React.ReactNode
}

const ChatWidget = ({ slug, greeting, color = '#3668fc', agentAvatar, renderBubble }: ChatWidgetProps) => {
  const [isOpen, setIsOpen] = useState(false)
  const [panelVisible, setPanelVisible] = useState(false)
  const [config, setConfig] = useState<AgentChatConfigInfo | null>(null)
  const [status, setStatus] = useState<'loading' | 'ok' | 'error' | 'unavailable'>('loading')

  const { messages, streaming, error, isCollecting, showActionButtons, inputDisabled, sendMessage, handleActionSelect } = useChatWidget(slug, greeting, config, isOpen)

  useEffect(() => {
    AgentService.getChatConfig(slug).then(result => {
      if (result.sucesso && result.dados) {
        setConfig(result.dados)
        setStatus('ok')
      } else if (result.mensagem?.includes('indisponivel')) {
        setStatus('unavailable')
      } else {
        setStatus('error')
      }
    }).catch(() => setStatus('error'))
  }, [slug])

  // Nome e imagem efetivos (feature 028): a imagem do agente vale mais que a do código de
  // incorporação; sem nenhuma, a padrão da Ava.
  const displayName = config?.displayName ?? config?.name
  const avatar = config?.imageUrl
    ? AgentImageService.resolveUrl(config.imageUrl)
    : agentAvatar ?? AgentImageService.resolveUrl(null)

  const handleOpen = () => {
    setIsOpen(true)
    // Delay para o avatar sair antes do painel aparecer
    setTimeout(() => setPanelVisible(true), renderBubble ? 800 : 0)
  }
  const handleClose = () => {
    setPanelVisible(false)
    setIsOpen(false)
  }

  return (
    <>
      {renderBubble
        ? renderBubble({ message: greeting, onClick: handleOpen, isOpen, color, agentName: displayName, imageSrc: avatar })
        : <ChatBubble message={greeting} onClick={handleOpen} isOpen={isOpen} color={color} agentAvatar={avatar} />
      }

      {isOpen && (
        <ChatPanel
          visible={panelVisible}
          title={displayName ?? 'Assistente'}
          avatar={avatar}
          color={color}
          subtitle={isCollecting ? 'Coletando dados...' : undefined}
          onClose={handleClose}
        >
          {status === 'loading' && (
            <div className="flex h-full items-center justify-center">
              <div
                className="h-6 w-6 animate-spin rounded-full border-2 border-t-2"
                style={{ borderColor: `${color}33`, borderTopColor: color }}
              />
            </div>
          )}

          {status === 'error' && (
            <div className="flex h-full items-center justify-center p-6 text-center">
              <p className="text-sm text-gray-500">Não foi possível conectar ao agente. Tente novamente mais tarde.</p>
            </div>
          )}

          {status === 'unavailable' && (
            <div className="flex h-full items-center justify-center p-6 text-center">
              <p className="text-sm text-gray-500">Este agente está indisponível no momento.</p>
            </div>
          )}

          {status === 'ok' && (
            <>
              {error && (
                <div className="mx-3 mt-3 rounded-lg bg-red-50 px-3 py-2 text-xs text-red-600">
                  {error}
                </div>
              )}
              <ChatWindow
                messages={messages}
                streaming={streaming}
                onSendMessage={sendMessage}
                agentName={displayName}
                agentAvatar={avatar}
                color={color}
                inputDisabled={inputDisabled}
                showActionButtons={showActionButtons}
                onActionSelect={handleActionSelect}
              />
            </>
          )}
        </ChatPanel>
      )}
    </>
  )
}

export default ChatWidget
