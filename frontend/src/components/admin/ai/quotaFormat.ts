/** Formatação do saldo e dos lotes de tokens (features 027 e 033). Funções puras. */

const numberFormat = new Intl.NumberFormat('pt-BR')

/** "4.200.000". */
export const formatTokens = (value: number) => numberFormat.format(value)

const toDate = (iso: string) => {
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? null : date
}

/** "09/01/2027" de um instante UTC, no fuso local. */
export const formatTokenDate = (iso: string) => toDate(iso)?.toLocaleDateString('pt-BR') ?? iso

/** "09/01/2027 14:10" de um instante UTC, no fuso local. */
export const formatTokenDateTime = (iso: string) => {
  const date = toDate(iso)
  if (!date) return iso
  return `${date.toLocaleDateString('pt-BR')} ${date.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}`
}
