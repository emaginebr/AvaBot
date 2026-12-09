import { useSyncExternalStore } from 'react'

// ---------- Movimento reduzido ----------

const REDUCED_MOTION_QUERY = '(prefers-reduced-motion: reduce)'

const reducedMotionList = (): MediaQueryList | null =>
  typeof window !== 'undefined' && typeof window.matchMedia === 'function' ? window.matchMedia(REDUCED_MOTION_QUERY) : null

const subscribeReducedMotion = (onChange: () => void) => {
  const list = reducedMotionList()
  list?.addEventListener('change', onChange)
  return () => list?.removeEventListener('change', onChange)
}

const getReducedMotion = () => reducedMotionList()?.matches ?? false

/** `prefers-reduced-motion: reduce` em tempo real. */
export const usePrefersReducedMotion = (): boolean => useSyncExternalStore(subscribeReducedMotion, getReducedMotion, () => false)

// ---------- Relógio (contagens regressivas) ----------

let currentNow = Date.now()
const clockListeners = new Set<() => void>()
let clockTimer: ReturnType<typeof setInterval> | null = null

const subscribeClock = (onTick: () => void) => {
  clockListeners.add(onTick)
  if (clockTimer == null) {
    currentNow = Date.now()
    clockTimer = setInterval(() => {
      currentNow = Date.now()
      clockListeners.forEach((listener) => listener())
    }, 1000)
  }
  return () => {
    clockListeners.delete(onTick)
    if (clockListeners.size === 0 && clockTimer != null) {
      clearInterval(clockTimer)
      clockTimer = null
    }
  }
}

const getNow = () => currentNow

/** Hora atual (ms), atualizada a cada segundo enquanto houver quem use. */
export const useNow = (): number => useSyncExternalStore(subscribeClock, getNow, getNow)
