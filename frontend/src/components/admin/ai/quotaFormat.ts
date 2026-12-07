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

/** Percentual usado, entre 0 e 100. */
export const usedPercent = (quota: TokenQuotaInfo) =>
  quota.quotaTokens > 0 ? Math.min(100, Math.round((quota.usedTokens / quota.quotaTokens) * 100)) : 100
