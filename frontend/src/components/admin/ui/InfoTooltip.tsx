import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState } from 'react'
import type { MouseEvent, PointerEvent, ReactNode } from 'react'
import { createPortal } from 'react-dom'
import AdminIcon from '../AdminIcon'
import { cx } from './cx'

interface InfoTooltipProps {
  /** Nome do item ("Consultoria personalizada"); vira "Saiba mais sobre {label}". */
  label: string
  /** Conteúdo do balão: texto curto, sem links nem botões. */
  children: ReactNode
  /** Preferência de posição; inverte se não couber. */
  placement?: 'top' | 'bottom'
  className?: string
}

/** Evento que garante uma dica aberta por vez (o detalhe é o id da que abriu). */
const OPEN_EVENT = 'infotooltip:open'
const HOVER_OPEN_MS = 120
const HOVER_CLOSE_MS = 150
/** Distância do balão até o botão e limite das bordas da janela. */
const GAP = 8

/**
 * Ícone de ajuda com balão (feature 033, design/spec.md §3). O balão fica num portal em
 * `document.body` com `position: fixed`, então nenhum `overflow` de cartão ou grade o corta.
 * Abre no hover (com atraso), no foco pelo teclado e no toque; fecha com Esc, no blur, ao tirar o
 * mouse do botão e do balão, e ao tocar fora. Fica no DOM mesmo fechado, para o
 * `aria-describedby` sempre resolver.
 */
const InfoTooltip = ({ label, children, placement = 'top', className }: InfoTooltipProps) => {
  const tipId = useId()
  const [open, setOpen] = useState(false)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const tipRef = useRef<HTMLDivElement>(null)
  const arrowRef = useRef<HTMLSpanElement>(null)
  const hoverTimer = useRef<ReturnType<typeof setTimeout> | null>(null)
  /** Foco vindo de um toque/clique no próprio botão: quem decide é o clique. */
  const pressed = useRef(false)
  /** Aberto pelo hover: o primeiro clique mantém aberto. */
  const hoverOpened = useRef(false)

  const clearHoverTimer = () => {
    if (hoverTimer.current) clearTimeout(hoverTimer.current)
    hoverTimer.current = null
  }

  const show = useCallback(() => {
    window.dispatchEvent(new CustomEvent<string>(OPEN_EVENT, { detail: tipId }))
    setOpen(true)
  }, [tipId])

  const hide = useCallback(() => {
    hoverOpened.current = false
    setOpen(false)
  }, [])

  const place = useCallback(() => {
    const button = buttonRef.current
    const tip = tipRef.current
    const arrow = arrowRef.current
    if (!button || !tip || !arrow) return
    const rect = button.getBoundingClientRect()
    const width = tip.offsetWidth
    const height = tip.offsetHeight
    const center = rect.left + rect.width / 2
    const left = Math.min(Math.max(GAP, center - width / 2), window.innerWidth - width - GAP)
    const above = rect.top - height - GAP
    const below = rect.bottom + GAP
    const fitsAbove = above >= GAP
    const fitsBelow = below + height <= window.innerHeight - GAP
    const showBelow = placement === 'bottom' ? fitsBelow || !fitsAbove : !fitsAbove
    tip.style.left = `${left}px`
    tip.style.top = `${showBelow ? below : above}px`
    arrow.style.left = `${center - left - 4}px`
    arrow.style.top = showBelow ? '-4px' : ''
    arrow.style.bottom = showBelow ? '' : '-4px'
  }, [placement])

  // Posição ao abrir e a cada rolagem ou redimensionamento.
  useLayoutEffect(() => {
    if (!open) return
    place()
    window.addEventListener('scroll', place, true)
    window.addEventListener('resize', place)
    return () => {
      window.removeEventListener('scroll', place, true)
      window.removeEventListener('resize', place)
    }
  }, [open, place])

  // Enquanto aberto: Esc fecha (sem mover o foco nem fechar o drawer do menu) e tocar fora fecha.
  useEffect(() => {
    if (!open) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return
      event.stopPropagation()
      hide()
    }
    const onPointerDown = (event: globalThis.PointerEvent) => {
      const target = event.target as Node | null
      if (target && (buttonRef.current?.contains(target) || tipRef.current?.contains(target))) return
      hide()
    }
    document.addEventListener('keydown', onKeyDown)
    document.addEventListener('pointerdown', onPointerDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.removeEventListener('pointerdown', onPointerDown)
    }
  }, [open, hide])

  // Uma dica aberta por vez.
  useEffect(() => {
    const onOtherOpen = (event: Event) => {
      if ((event as CustomEvent<string>).detail !== tipId) hide()
    }
    window.addEventListener(OPEN_EVENT, onOtherOpen)
    return () => window.removeEventListener(OPEN_EVENT, onOtherOpen)
  }, [tipId, hide])

  useEffect(() => {
    const timer = hoverTimer
    return () => {
      if (timer.current) clearTimeout(timer.current)
    }
  }, [])

  const handlePointerEnter = (event: PointerEvent) => {
    if (event.pointerType !== 'mouse') return
    clearHoverTimer()
    hoverTimer.current = setTimeout(() => {
      hoverOpened.current = true
      show()
    }, HOVER_OPEN_MS)
  }

  const handlePointerLeave = (event: PointerEvent) => {
    if (event.pointerType !== 'mouse') return
    clearHoverTimer()
    hoverTimer.current = setTimeout(hide, HOVER_CLOSE_MS)
  }

  const handleClick = (event: MouseEvent<HTMLButtonElement>) => {
    // Não marca o rádio do cartão de plano nem segue o label que o cobre.
    event.preventDefault()
    event.stopPropagation()
    clearHoverTimer()
    const keepOpen = open && event.detail > 0 && hoverOpened.current
    pressed.current = false
    hoverOpened.current = false
    if (open && !keepOpen) setOpen(false)
    else show()
  }

  const state = open ? 'open' : 'closed'

  return (
    <>
      <button
        ref={buttonRef}
        type="button"
        aria-label={`Saiba mais sobre ${label}`}
        aria-describedby={tipId}
        data-state={state}
        onPointerEnter={handlePointerEnter}
        onPointerLeave={handlePointerLeave}
        onPointerDown={() => {
          pressed.current = true
        }}
        onFocus={() => {
          if (!pressed.current) show()
        }}
        onBlur={() => {
          pressed.current = false
          hide()
        }}
        onClick={handleClick}
        className={cx(
          'relative z-10 -my-1 inline-grid h-6 w-6 flex-none cursor-pointer place-items-center rounded-full text-ink-3',
          'hover:bg-ava-50 hover:text-ava-700 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-ava-600',
          'data-[state=open]:bg-ava-50 data-[state=open]:text-ava-700',
          "pointer-coarse:after:absolute pointer-coarse:after:-inset-2.5 pointer-coarse:after:content-['']",
          className,
        )}
      >
        <AdminIcon name="info" className="h-3.5 w-3.5" />
      </button>
      {createPortal(
        <div
          ref={tipRef}
          id={tipId}
          role="tooltip"
          data-state={state}
          onPointerEnter={handlePointerEnter}
          onPointerLeave={handlePointerLeave}
          className={cx(
            'invisible fixed top-0 left-0 z-50 w-max max-w-[min(280px,calc(100vw-16px))] rounded-xl bg-ink px-3 py-2.5 font-ui',
            'text-left text-[12.5px] leading-[1.45] font-normal text-white opacity-0 shadow-pop',
            'data-[state=open]:visible data-[state=open]:animate-modal-fade data-[state=open]:opacity-100 motion-reduce:animate-none',
          )}
        >
          {children}
          <span ref={arrowRef} aria-hidden="true" className="absolute h-2 w-2 rotate-45 bg-ink" />
        </div>,
        document.body,
      )}
    </>
  )
}

export default InfoTooltip
