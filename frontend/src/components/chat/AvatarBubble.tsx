import { useEffect, useState } from 'react'
import { AgentImageService } from '../../Services/AgentImageService'
import type { WidgetAvatarVariant } from '../../types/agent'
import { AVA_PRIMARY, onPrimaryOr, primaryOr } from '../../utils/widgetColor'

interface AvatarBubbleProps {
  message: string
  onClick: () => void
  isOpen: boolean
  /** Ilustração do site; sem ela, a imagem do agente ou a padrão da Ava (feature 028). */
  avatarSrc?: string
  /** Nome efetivo do agente (feature 028), usado no texto alternativo. */
  agentName?: string
  /** Cor do balão; sem ela, a do agente (`--ava-primary`) ou o azul padrão. */
  color?: string
  /** Painel admin: no celular, sem o balão de fala (o avatar segue o estilo "Grande"). */
  compact?: boolean
  /**
   * Feature 039: estilo do avatar. Grande 220 px (110 no celular), Pequeno 120 px (80 no celular),
   * Redondo círculo de 64 px (56 no celular) com borda na cor do agente.
   */
  variant?: WidgetAvatarVariant
  /** Feature 039: com ela, mostra o "×" no canto do avatar ("Fechar assistente"). */
  onClose?: () => void
  /** Feature 039: prévia do painel — posição relativa dentro do quadro, em vez de fixa na tela. */
  preview?: boolean
}

const AVATAR_SIZE: Record<WidgetAvatarVariant, string> = {
  large: 'h-[110px] sm:h-[220px]',
  small: 'h-[80px] sm:h-[120px]',
  round: 'h-14 w-14 sm:h-16 sm:w-16',
}

const AvatarBubble = ({
  message,
  onClick,
  isOpen,
  avatarSrc,
  agentName,
  color,
  compact = false,
  variant = 'large',
  onClose,
  preview = false,
}: AvatarBubbleProps) => {
  const imageSrc = avatarSrc ?? AgentImageService.resolveUrl(null)
  // Cor explícita (páginas internas) ou a do agente pelas variáveis CSS; texto com contraste.
  const bubbleColor = primaryOr(color)
  const bubbleText = onPrimaryOr(color)
  const isRound = variant === 'round'
  const [showAvatar, setShowAvatar] = useState(false)
  const [showBubble, setShowBubble] = useState(false)
  const [leaving, setLeaving] = useState(false)
  const [hidden, setHidden] = useState(false)

  const [prevOpen, setPrevOpen] = useState(isOpen)

  // Troca de isOpen: ajuste de estado durante o render (sem setState síncrono em efeito).
  if (prevOpen !== isOpen) {
    setPrevOpen(isOpen)
    if (isOpen) {
      // Start leaving: first fade bubble, then slide avatar down
      setShowBubble(false)
      setLeaving(true)
    } else if (hidden) {
      // Re-entering: reset hidden
      setHidden(false)
      setLeaving(false)
      setShowAvatar(false)
      setShowBubble(false)
    }
  }

  // Entrance animation (on mount and when re-entering) and exit animation (when isOpen becomes true)
  useEffect(() => {
    if (!isOpen) {
      const t1 = setTimeout(() => setShowAvatar(true), 300)
      const t2 = setTimeout(() => setShowBubble(true), 1100)
      return () => { clearTimeout(t1); clearTimeout(t2) }
    }

    let t2: ReturnType<typeof setTimeout> | undefined
    const t = setTimeout(() => {
      setShowAvatar(false)
      t2 = setTimeout(() => setHidden(true), 700)
    }, 300)
    return () => { clearTimeout(t); if (t2) clearTimeout(t2) }
  }, [isOpen])

  if (hidden) return null

  const position = preview ? 'relative' : 'fixed bottom-0 right-6 z-50'
  const openLabel = agentName ? `Abrir chat com ${agentName}` : 'Abrir chat'

  return (
    <div className={`${position} pointer-events-none${isRound ? ' pb-6' : ''}`}>
      <div className="group flex flex-col items-end">
        {/* Balão de fala (o avatar é o botão acessível; este repete o clique) */}
        <button
          type="button"
          onClick={onClick}
          disabled={leaving}
          tabIndex={-1}
          aria-hidden="true"
          className={`pointer-events-auto relative mb-2 max-w-56 rounded-2xl px-4 py-3 text-left text-sm font-medium shadow-lg${compact ? ' max-sm:hidden' : ''}${isRound ? ' mb-3' : ''}`}
          style={{
            backgroundColor: bubbleColor,
            color: bubbleText,
            opacity: showBubble ? 1 : 0,
            transform: showBubble ? 'translateY(0) scale(1)' : 'translateY(10px) scale(0.9)',
            transition: 'opacity 400ms ease, transform 400ms ease',
          }}
        >
          {message}
          <span
            className={`absolute -bottom-2 h-0 w-0 border-l-[8px] border-r-[8px] border-t-[8px] border-l-transparent border-r-transparent ${isRound ? 'right-6' : 'right-8'}`}
            style={{ borderTopColor: bubbleColor }}
          />
        </button>

        {/* Avatar */}
        <div
          className={`relative ${AVATAR_SIZE[variant]}`}
          style={{
            opacity: showAvatar ? 1 : 0,
            transform: showAvatar ? 'translateY(0)' : 'translateY(80px)',
            transition: leaving
              ? 'opacity 600ms ease, transform 600ms ease'
              : 'opacity 700ms ease-out, transform 700ms ease-out',
            filter: isRound ? undefined : 'drop-shadow(0 8px 16px rgba(0,0,0,0.3))',
          }}
        >
          <button
            type="button"
            onClick={onClick}
            disabled={leaving}
            aria-label={openLabel}
            className={
              isRound
                ? 'pointer-events-auto block h-full w-full overflow-hidden rounded-full border-[3px] bg-white shadow-lg transition-transform duration-300 group-hover:scale-105'
                : 'pointer-events-auto block h-full'
            }
            style={isRound ? { borderColor: bubbleColor } : undefined}
          >
            <img
              src={imageSrc}
              alt={agentName ?? 'Assistente'}
              className={
                isRound
                  ? 'h-full w-full object-cover object-top'
                  : 'h-full w-auto object-contain transition-transform duration-300 group-hover:scale-105'
              }
            />
          </button>

          {onClose && (
            <button
              type="button"
              onClick={(e) => {
                e.stopPropagation()
                onClose()
              }}
              disabled={leaving}
              aria-label="Fechar assistente"
              title="Fechar assistente"
              className={`pointer-events-auto absolute flex h-6 w-6 items-center justify-center rounded-full bg-white text-gray-600 shadow-md ring-1 ring-gray-200 transition-colors hover:bg-gray-100 hover:text-gray-900 focus-visible:outline-2 focus-visible:outline-offset-2 ${isRound ? '-right-1 -top-1' : 'right-0 top-0'}`}
              style={{ outlineColor: AVA_PRIMARY }}
            >
              <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" fill="currentColor" className="h-3.5 w-3.5" aria-hidden="true">
                <path d="M6.28 5.22a.75.75 0 00-1.06 1.06L8.94 10l-3.72 3.72a.75.75 0 101.06 1.06L10 11.06l3.72 3.72a.75.75 0 101.06-1.06L11.06 10l3.72-3.72a.75.75 0 00-1.06-1.06L10 8.94 6.28 5.22z" />
              </svg>
            </button>
          )}
        </div>
      </div>
    </div>
  )
}

export default AvatarBubble
