import { useEffect, useRef, useState } from 'react'
import { usePrefersReducedMotion } from '../../hooks/useMediaPreferences'

export type DemoMsg = {
  from: 'user' | 'ava'
  text: string
  delay: number
  typing?: number
}

export type ShownMsg = DemoMsg & { time: string }

const formatTime = (offset: number) => {
  const d = new Date(Date.now() - offset)
  return d.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })
}

const withTimes = (script: DemoMsg[]): ShownMsg[] =>
  script.map((msg, i) => ({ ...msg, time: formatTime((script.length - i) * 1000) }))

/**
 * Roteiro animado dos demos de canal (WhatsApp e Telegram): começa quando o quadro entra na tela,
 * repete em loop e, com `prefers-reduced-motion`, mostra o roteiro inteiro parado.
 */
export const useScriptedChat = (script: DemoMsg[]) => {
  const reduceMotion = usePrefersReducedMotion()
  const [visible, setVisible] = useState<ShownMsg[]>([])
  const [typing, setTyping] = useState<'user' | 'ava' | null>(null)
  const [started, setStarted] = useState(false)
  const [staticMessages] = useState(() => withTimes(script))
  const rootRef = useRef<HTMLDivElement | null>(null)
  const scrollRef = useRef<HTMLDivElement | null>(null)

  useEffect(() => {
    if (!rootRef.current) return
    const obs = new IntersectionObserver(
      (entries) => {
        if (entries[0].isIntersecting) {
          setStarted(true)
          obs.disconnect()
        }
      },
      { threshold: 0.3 },
    )
    obs.observe(rootRef.current)
    return () => obs.disconnect()
  }, [])

  useEffect(() => {
    if (!started || reduceMotion) return
    let cancelled = false
    const timers: ReturnType<typeof setTimeout>[] = []
    const wait = (ms: number) =>
      new Promise<void>((res) => {
        timers.push(setTimeout(res, ms))
      })

    // O roteiro começa vazio (estado inicial); a cada volta, limpa depois da pausa.
    const run = async () => {
      for (;;) {
        for (let i = 0; i < script.length; i++) {
          const msg = script[i]
          await wait(msg.delay)
          if (cancelled) return

          if (msg.typing) {
            setTyping(msg.from)
            await wait(msg.typing)
            if (cancelled) return
          }
          setTyping(null)
          setVisible((v) => [...v, { ...msg, time: formatTime((script.length - i) * 1000) }])
        }

        // Pausa antes de recomeçar.
        await wait(4500)
        if (cancelled) return
        setVisible([])
        setTyping(null)
      }
    }

    void run()
    return () => {
      cancelled = true
      timers.forEach(clearTimeout)
    }
  }, [started, reduceMotion, script])

  const messages = reduceMotion ? staticMessages : visible
  const typingNow = reduceMotion ? null : typing

  useEffect(() => {
    if (scrollRef.current) {
      scrollRef.current.scrollTop = scrollRef.current.scrollHeight
    }
  }, [messages, typingNow])

  return { rootRef, scrollRef, messages, typing: typingNow }
}
