import { useEffect, useState } from 'react'
import { AgentImageService } from '../../Services/AgentImageService'

interface AvatarBubbleProps {
  message: string
  onClick: () => void
  isOpen: boolean
  /** Ilustração do site; sem ela, a imagem do agente ou a padrão da Ava (feature 028). */
  avatarSrc?: string
  /** Nome efetivo do agente (feature 028), usado no texto alternativo. */
  agentName?: string
  color?: string
  /** Painel admin: no celular, avatar menor e sem o balão de fala (no desktop, igual ao padrão). */
  compact?: boolean
}

const AvatarBubble = ({ message, onClick, isOpen, avatarSrc, agentName, color = '#3668fc', compact = false }: AvatarBubbleProps) => {
  const imageSrc = avatarSrc ?? AgentImageService.resolveUrl(null)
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

  return (
    <div className="fixed bottom-0 right-6 z-50 pointer-events-none">
      <button
        onClick={onClick}
        className="group flex flex-col items-end pointer-events-auto"
        aria-label={agentName ? `Abrir chat com ${agentName}` : 'Abrir chat'}
        disabled={leaving}
      >
        {/* Balao de fala */}
        <div
          className={`relative mb-2 max-w-56 rounded-2xl px-4 py-3 text-sm font-medium text-white shadow-lg${compact ? ' max-sm:hidden' : ''}`}
          style={{
            backgroundColor: color,
            opacity: showBubble ? 1 : 0,
            transform: showBubble ? 'translateY(0) scale(1)' : 'translateY(10px) scale(0.9)',
            transition: 'opacity 400ms ease, transform 400ms ease',
          }}
        >
          {message}
          <div
            className="absolute -bottom-2 right-8 h-0 w-0 border-l-[8px] border-r-[8px] border-t-[8px] border-l-transparent border-r-transparent"
            style={{ borderTopColor: color }}
          />
        </div>
        {/* Avatar */}
        <div
          className={compact ? 'h-[110px] sm:h-[220px]' : undefined}
          style={{
            height: compact ? undefined : 220,
            opacity: showAvatar ? 1 : 0,
            transform: showAvatar ? 'translateY(0)' : 'translateY(80px)',
            transition: leaving
              ? 'opacity 600ms ease, transform 600ms ease'
              : 'opacity 700ms ease-out, transform 700ms ease-out',
            filter: 'drop-shadow(0 8px 16px rgba(0,0,0,0.3))',
          }}
        >
          <img
            src={imageSrc}
            alt={agentName ?? 'Assistente'}
            className="h-full w-auto object-contain transition-transform duration-300 group-hover:scale-105"
          />
        </div>
      </button>
    </div>
  )
}

export default AvatarBubble
