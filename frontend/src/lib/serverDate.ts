/**
 * Converte uma data da API em milissegundos. As datas do backend são UTC; quando vêm sem fuso
 * ("2026-12-09T14:00:00"), o `Z` é acrescentado para não serem lidas como hora local.
 * Null para valor ausente ou ilegível.
 */
export const parseServerDate = (value: string | null | undefined): number | null => {
  if (!value) return null
  const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(value)
  const ms = Date.parse(hasZone ? value : `${value}Z`)
  return Number.isNaN(ms) ? null : ms
}

/** "0:42" / "12:30" (minutos e segundos restantes). */
export const formatCountdown = (ms: number): string => {
  const total = Math.max(0, Math.ceil(ms / 1000))
  const minutes = Math.floor(total / 60)
  const seconds = total % 60
  return `${minutes}:${seconds.toString().padStart(2, '0')}`
}
