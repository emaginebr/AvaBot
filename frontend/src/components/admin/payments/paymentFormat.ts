/** Formatação e validação dos pagamentos (feature 032). Funções puras, sem log. */

export const onlyDigits = (value: string) => value.replace(/\D/g, '')

const integerFormat = new Intl.NumberFormat('pt-BR')

/** "5.000.000". */
export const formatInteger = (value: number) => integerFormat.format(value)

/** "R$ 24,75". */
export const formatBrl = (amount: number, currency = 'BRL') =>
  new Intl.NumberFormat('pt-BR', { style: 'currency', currency: currency || 'BRL' }).format(amount)

/** "US$ 4,50". */
export const formatUsd = (amount: number) => new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'USD' }).format(amount)

/** "09/12/2026 15:00". */
export const formatDateTime = (iso: string) => {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return iso
  return `${date.toLocaleDateString('pt-BR')} ${date.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}`
}

/** "2026-12-11" → "11/12/2026", sem passar por fuso horário (data pura). */
export const formatDateOnly = (value: string) => {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value)
  if (match) return `${match[3]}/${match[2]}/${match[1]}`
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString('pt-BR')
}

/** "2026-12-11" ou ISO → Date local à meia-noite (data pura, sem fuso). */
const toLocalDate = (value: string) => {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value)
  return match ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : new Date(value)
}

/** "08/01" (dia e mês) de uma data pura ou ISO, somando `days` dias. */
export const formatDayMonth = (value: string, days = 0) => {
  const date = toLocalDate(value)
  if (Number.isNaN(date.getTime())) return value
  date.setDate(date.getDate() + days)
  return date.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })
}

/** "MASTERCARD" → "Mastercard". */
export const cardBrandName = (brand: string | null | undefined) =>
  brand ? `${brand.charAt(0).toUpperCase()}${brand.slice(1).toLowerCase()}` : 'Cartão'

/** "Cartão Visa •••• 1234" (sem bandeira: "Cartão •••• 1234"). */
export const formatCardSummary = (card: { brand: string | null; last4: string | null }) => {
  const brand = card.brand ? `Cartão ${cardBrandName(card.brand)}` : 'Cartão'
  return card.last4 ? `${brand} •••• ${card.last4}` : brand
}

// ---------- CPF / CNPJ ----------

const allSameDigits = (digits: string) => /^(\d)\1+$/.test(digits)

export const isValidCpf = (value: string) => {
  const cpf = onlyDigits(value)
  if (cpf.length !== 11 || allSameDigits(cpf)) return false
  const check = (length: number) => {
    let sum = 0
    for (let i = 0; i < length; i++) sum += Number(cpf[i]) * (length + 1 - i)
    const rest = (sum * 10) % 11
    return rest === 10 ? 0 : rest
  }
  return check(9) === Number(cpf[9]) && check(10) === Number(cpf[10])
}

export const isValidCnpj = (value: string) => {
  const cnpj = onlyDigits(value)
  if (cnpj.length !== 14 || allSameDigits(cnpj)) return false
  const check = (length: number) => {
    const weights = length === 12 ? [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] : [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]
    let sum = 0
    for (let i = 0; i < length; i++) sum += Number(cnpj[i]) * weights[i]
    const rest = sum % 11
    return rest < 2 ? 0 : 11 - rest
  }
  return check(12) === Number(cnpj[12]) && check(13) === Number(cnpj[13])
}

export const isValidCpfCnpj = (value: string) => {
  const digits = onlyDigits(value)
  return digits.length === 11 ? isValidCpf(digits) : digits.length === 14 ? isValidCnpj(digits) : false
}

/** Máscara progressiva: até 11 dígitos como CPF (000.000.000-00), depois CNPJ (00.000.000/0000-00). */
export const formatCpfCnpj = (value: string) => {
  const d = onlyDigits(value).slice(0, 14)
  if (d.length <= 11) {
    return d
      .replace(/^(\d{3})(\d)/, '$1.$2')
      .replace(/^(\d{3})\.(\d{3})(\d)/, '$1.$2.$3')
      .replace(/\.(\d{3})(\d{1,2})$/, '.$1-$2')
  }
  return d
    .replace(/^(\d{2})(\d)/, '$1.$2')
    .replace(/^(\d{2})\.(\d{3})(\d)/, '$1.$2.$3')
    .replace(/\.(\d{3})(\d)/, '.$1/$2')
    .replace(/(\d{4})(\d{1,2})$/, '$1-$2')
}

// ---------- Cartão ----------

export type CardBrand = 'visa' | 'mastercard' | 'amex' | 'elo' | 'hipercard' | 'diners' | 'discover' | 'jcb'

export const CARD_BRAND_LABELS: Record<CardBrand, string> = {
  visa: 'Visa',
  mastercard: 'Mastercard',
  amex: 'American Express',
  elo: 'Elo',
  hipercard: 'Hipercard',
  diners: 'Diners Club',
  discover: 'Discover',
  jcb: 'JCB',
}

/**
 * Bandeira do cartão salvo para exibição (feature 034, design §2): "MASTERCARD" → "Mastercard",
 * "AMEX" → "American Express". Bandeira desconhecida: só a inicial maiúscula; sem bandeira, "Cartão".
 */
export const savedCardBrandName = (brand: string | null | undefined) => {
  const key = (brand ?? '').trim().toLowerCase().replace(/[\s_-]+/g, '')
  if (!key) return 'Cartão'
  if (key === 'americanexpress') return CARD_BRAND_LABELS.amex
  if (key === 'dinersclub') return CARD_BRAND_LABELS.diners
  if (key in CARD_BRAND_LABELS) return CARD_BRAND_LABELS[key as CardBrand]
  return cardBrandName(brand?.trim())
}

/** "Mastercard •••• 8275" (texto puro, para strings; na tela, use `SavedCardLabel`). */
export const savedCardText = (card: { brand: string | null; last4: string }) =>
  `${savedCardBrandName(card.brand)} •••• ${card.last4}`

// Ordem importa: Elo e Hipercard têm prefixos que caem nas faixas de Visa/Mastercard/Discover.
const BRAND_PATTERNS: [CardBrand, RegExp][] = [
  ['elo', /^(4011(78|79)|43(1274|8935)|45(1416|7393|763(1|2))|50(4175|6699|67[0-7]\d|9\d{3})|627780|63(6297|6368)|650(0(3[1-3]|[4-9]\d)|4(0[5-9]|[1-3]\d|8[5-9]|9\d)|5([0-2]\d|3[0-8]|4[1-9]|[5-8]\d|9[0-8])|7(0\d|1[0-8]|2[0-7])|9(0[1-9]|[1-6]\d|7[0-8]))|6516(5[2-9]|[6-7]\d)|6550([0-1]\d|2[1-9]|[3-4]\d|5[0-8]))/],
  ['hipercard', /^(606282|3841(0|4|6)0)/],
  ['amex', /^3[47]/],
  ['diners', /^3(0[0-5]|[68])/],
  ['jcb', /^35(2[89]|[3-8])/],
  ['discover', /^6(011|5)/],
  ['mastercard', /^(5[1-5]|2(2[2-9]|[3-6]|7[01]|720))/],
  ['visa', /^4/],
]

/** Bandeira pelo prefixo do número (só dígitos). */
export const detectCardBrand = (digits: string): CardBrand | null => {
  for (const [brand, pattern] of BRAND_PATTERNS) if (pattern.test(digits)) return brand
  return null
}

/** Algoritmo de Luhn (mod 10). */
export const isLuhnValid = (digits: string) => {
  if (!/^\d+$/.test(digits)) return false
  let sum = 0
  let double = false
  for (let i = digits.length - 1; i >= 0; i--) {
    let n = Number(digits[i])
    if (double) {
      n *= 2
      if (n > 9) n -= 9
    }
    sum += n
    double = !double
  }
  return sum % 10 === 0
}

export const isValidCardNumber = (digits: string) => digits.length >= 13 && digits.length <= 19 && isLuhnValid(digits)

/** "5162 3062 1937 8829" (Amex: 4-6-5). */
export const formatCardNumber = (value: string) => {
  const d = onlyDigits(value).slice(0, 19)
  if (detectCardBrand(d) === 'amex') {
    return [d.slice(0, 4), d.slice(4, 10), d.slice(10, 15)].filter(Boolean).join(' ')
  }
  return d.replace(/(\d{4})(?=\d)/g, '$1 ')
}

/** "05/28". */
export const formatExpiry = (value: string) => {
  const d = onlyDigits(value).slice(0, 4)
  return d.length > 2 ? `${d.slice(0, 2)}/${d.slice(2)}` : d
}

/** Validade "MM/AA" → mês e ano com 4 dígitos, ou null se inválida. */
export const parseExpiry = (value: string): { month: string; year: string } | null => {
  const d = onlyDigits(value)
  if (d.length !== 4) return null
  const month = Number(d.slice(0, 2))
  if (month < 1 || month > 12) return null
  return { month: d.slice(0, 2), year: `20${d.slice(2)}` }
}

/** O cartão vence no último dia do mês da validade. */
export const isExpiryPast = (month: string, year: string, now = new Date()) => {
  const y = Number(year)
  const m = Number(month)
  return y < now.getFullYear() || (y === now.getFullYear() && m < now.getMonth() + 1)
}

/** "01310-100". */
export const formatCep = (value: string) => {
  const d = onlyDigits(value).slice(0, 8)
  return d.length > 5 ? `${d.slice(0, 5)}-${d.slice(5)}` : d
}

/** "(11) 99999-9999" ou "(11) 3333-4444". */
export const formatPhone = (value: string) => {
  const d = onlyDigits(value).slice(0, 11)
  if (d.length <= 2) return d.length ? `(${d}` : ''
  const ddd = d.slice(0, 2)
  const rest = d.slice(2)
  const split = d.length === 11 ? 5 : 4
  return rest.length > split ? `(${ddd}) ${rest.slice(0, split)}-${rest.slice(split)}` : `(${ddd}) ${rest}`
}

export const isValidEmail = (value: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim())
