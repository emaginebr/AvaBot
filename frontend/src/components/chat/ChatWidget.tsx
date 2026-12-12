import { useEffect, useState } from 'react'
import { AgentImageService } from '../../Services/AgentImageService'
import { AgentService } from '../../Services/AgentService'
import type { AgentChatConfigInfo } from '../../types/agent'
import useChatWidget from '../../hooks/useChatWidget'
import { AVA_PRIMARY, AVA_PRIMARY_SOFT, DEFAULT_WIDGET_COLOR, normalizeHex, widgetCssVars } from '../../utils/widgetColor'
import AvatarBubble from './AvatarBubble'
import ChatPanel from './ChatPanel'
import ChatWindow from './ChatWindow'

/** Mensagem do balão quando nem o agente nem a página definem uma. */
const DEFAULT_GREETING = 'Olá! Como posso ajudar?'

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
  /** Valor inicial enquanto o `chat-config` carrega; depois vale a mensagem do agente (feature 039). */
  greeting?: string
  /** Valor inicial enquanto o `chat-config` carrega; depois vale a cor do agente (feature 039). */
  color?: string
  agentAvatar?: string
  /** Páginas internas (Landing, Abipesca) desenham o próprio avatar. */
  renderBubble?: (props: BubbleProps) => React.ReactNode
}

/** Feature 039: o visitante fechou o assistente nesta sessão do navegador. */
const closedKey = (slug: string) => `avabot:closed:${slug}`

const readClosed = (slug: string): boolean => {
  try {
    return window.sessionStorage.getItem(closedKey(slug)) === '1'
  } catch {
    // sessionStorage bloqueado (iframe de terceiros, modo restrito): nunca começa fechado.
    return false
  }
}

const ChatWidget = ({ slug, greeting, color, agentAvatar, renderBubble }: ChatWidgetProps) => {
  const [isOpen, setIsOpen] = useState(false)
  const [panelVisible, setPanelVisible] = useState(false)
  const [config, setConfig] = useState<AgentChatConfigInfo | null>(null)
  const [status, setStatus] = useState<'loading' | 'ok' | 'error' | 'unavailable'>('loading')
  const [closed, setClosed] = useState(() => readClosed(slug))

  // Aparência efetiva (feature 039): a do agente vale mais que a da página.
  const effectiveColor = normalizeHex(config?.color) ?? normalizeHex(color) ?? DEFAULT_WIDGET_COLOR
  const effectiveGreeting = config?.greeting?.trim() || greeting || DEFAULT_GREETING

  const { messages, streaming, error, isCollecting, showActionButtons, inputDisabled, sendMessage, handleActionSelect } = useChatWidget(slug, effectiveGreeting, config, isOpen)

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
    setTimeout(() => setPanelVisible(true), 800)
  }
  const handleClose = () => {
    setPanelVisible(false)
    setIsOpen(false)
  }
  // "×" do avatar: some avatar, balão e janela até a próxima visita.
  const handleDismiss = () => {
    try {
      window.sessionStorage.setItem(closedKey(slug), '1')
    } catch {
      // Sem sessionStorage, fecha só até recarregar a página.
    }
    setPanelVisible(false)
    setIsOpen(false)
    setClosed(true)
  }

  if (closed) return null

  const renderDefaultBubble = () => {
    // Espera o chat-config para não trocar de estilo na frente do visitante.
    if (status === 'loading') return null
    return (
      <AvatarBubble
        message={effectiveGreeting}
        onClick={handleOpen}
        isOpen={isOpen}
        avatarSrc={avatar}
        agentName={displayName}
        variant={config?.avatarStyle ?? 'large'}
        onClose={config?.allowClose ? handleDismiss : undefined}
      />
    )
  }

  return (
    <div className="contents" style={widgetCssVars(effectiveColor)}>
      {renderBubble
        ? renderBubble({ message: effectiveGreeting, onClick: handleOpen, isOpen, color: effectiveColor, agentName: displayName, imageSrc: avatar })
        : renderDefaultBubble()
      }

      {isOpen && (
        <ChatPanel
          visible={panelVisible}
          title={displayName ?? 'Assistente'}
          avatar={avatar}
          subtitle={isCollecting ? 'Coletando dados...' : undefined}
          onClose={handleClose}
        >
          {status === 'loading' && (
            <div className="flex h-full items-center justify-center">
              <div
                className="h-6 w-6 animate-spin rounded-full border-2 border-t-2"
                style={{ borderColor: AVA_PRIMARY_SOFT, borderTopColor: AVA_PRIMARY }}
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
                inputDisabled={inputDisabled}
                showActionButtons={showActionButtons}
                onActionSelect={handleActionSelect}
              />
            </>
          )}
        </ChatPanel>
      )}
    </div>
  )
}

export default ChatWidget
