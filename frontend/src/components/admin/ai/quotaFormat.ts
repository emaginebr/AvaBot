import type { TokenQuotaInfo } from '../../../types/aiConfig'

const numberFormat = new Intl.NumberFormat('pt-BR')

export const formatTokens = (value: number) => numberFormat.format(value)

const MONTHS = [
  'janeiro', 'fevereiro', 'março', 'abril', 'maio', 'junho',
  'julho', 'agosto', 'setembro', 'outubro', 'novembro', 'dezembro',
]

/** "1º de janeiro" a partir de "2027-01-01" (sem fuso: a data já é do horário de Brasília). */
export const formatRenewal = (isoDate: string) => {
  const [, month, day] = isoDate.split('-').map(Number)
  if (!month || !day) return isoDate
  return `${day === 1 ? '1º' : day} de ${MONTHS[month - 1]}`
}

/** Saldo mensal (tokens do plano). Antes da feature 028 o servidor só mandava quota/used. */
export const monthlyOf = (quota: TokenQuotaInfo) => {
  const total = quota.monthlyQuotaTokens ?? quota.quotaTokens
  const used = quota.monthlyUsedTokens ?? quota.usedTokens
  const remaining = quota.monthlyRemainingTokens ?? Math.max(0, total - used)
  return { quota: total, used, remaining }
}

/** Percentual usado da cota mensal, entre 0 e 100. */
export const usedPercent = (quota: TokenQuotaInfo) => {
  const monthly = monthlyOf(quota)
  return monthly.quota > 0 ? Math.min(100, Math.round((monthly.used / monthly.quota) * 100)) : 100
}
