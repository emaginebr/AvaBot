import type { CSSProperties } from 'react'
import type { AgentWidgetAvatarStyle, WidgetAvatarVariant } from '../types/agent'

/** Feature 039: cor padrão do chat (o azul de sempre). */
export const DEFAULT_WIDGET_COLOR = '#3668fc'

/** Feature 039: mensagem do balão quando o agente não define uma. */
export const DEFAULT_WIDGET_GREETING = 'Olá! Como posso ajudar?'

/** Feature 039: estilo do avatar gravado no agente (1, 2, 3) → variante do `AvatarBubble`. */
export const WIDGET_AVATAR_VARIANT: Record<AgentWidgetAvatarStyle, WidgetAvatarVariant> = { 1: 'large', 2: 'small', 3: 'round' }

/** Texto escuro usado sobre cores claras. */
const DARK_TEXT = '#111827'
const WHITE = '#ffffff'

/**
 * Referências às variáveis CSS do widget, com o azul padrão como reserva: telas que não definem a
 * cor (chat do painel, por exemplo) continuam iguais.
 */
export const AVA_PRIMARY = `var(--ava-primary, ${DEFAULT_WIDGET_COLOR})`
export const AVA_ON_PRIMARY = `var(--ava-on-primary, ${WHITE})`
export const AVA_PRIMARY_SOFT = 'var(--ava-primary-soft, #eef4ff)'
export const AVA_PRIMARY_STRONG = 'var(--ava-primary-strong, #1f45f1)'

const HEX_RE = /^#[0-9a-f]{6}$/

/** `abc`, `#ABC`, ` #AaBbCc ` → `#aabbcc`; devolve `null` se não for uma cor hexadecimal. */
export function normalizeHex(value: string | null | undefined): string | null {
  if (!value) return null
  let v = value.trim().toLowerCase()
  if (!v.startsWith('#')) v = `#${v}`
  if (/^#[0-9a-f]{3}$/.test(v)) v = `#${v[1]}${v[1]}${v[2]}${v[2]}${v[3]}${v[3]}`
  return HEX_RE.test(v) ? v : null
}

/** Valida o formato aceito pela API: `#RRGGBB`. */
export function isValidHex(value: string | null | undefined): boolean {
  return typeof value === 'string' && /^#[0-9A-Fa-f]{6}$/.test(value.trim())
}

const channel = (c: number): number => {
  const s = c / 255
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
}

/** Luminância relativa (WCAG 2.x), de 0 (preto) a 1 (branco). */
export function relativeLuminance(hex: string): number {
  const v = normalizeHex(hex) ?? DEFAULT_WIDGET_COLOR
  const r = parseInt(v.slice(1, 3), 16)
  const g = parseInt(v.slice(3, 5), 16)
  const b = parseInt(v.slice(5, 7), 16)
  return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)
}

/** Razão de contraste (WCAG) entre duas cores, de 1 a 21. */
export function contrastRatio(a: string, b: string): number {
  const la = relativeLuminance(a)
  const lb = relativeLuminance(b)
  const [hi, lo] = la >= lb ? [la, lb] : [lb, la]
  return (hi + 0.05) / (lo + 0.05)
}

/** Cor do texto sobre `hex`: branco se o contraste com branco for ≥ 4,5; senão, quase preto. */
export function onColor(hex: string): string {
  return contrastRatio(hex, WHITE) >= 4.5 ? WHITE : DARK_TEXT
}

/** Cor de destaque: a explícita (ex.: chat do painel) ou a do agente via variável CSS. */
export function primaryOr(color?: string | null): string {
  return color || AVA_PRIMARY
}

/** Cor do texto sobre o destaque: calculada para a cor explícita ou a do agente via variável CSS. */
export function onPrimaryOr(color?: string | null): string {
  return color ? onColor(color) : AVA_ON_PRIMARY
}

/** Variáveis CSS da cor do agente, para o elemento raiz do widget, da página de chat e da prévia. */
export function widgetCssVars(hex: string | null | undefined): CSSProperties {
  const primary = normalizeHex(hex) ?? DEFAULT_WIDGET_COLOR
  return {
    '--ava-primary': primary,
    '--ava-on-primary': onColor(primary),
    '--ava-primary-soft': `color-mix(in srgb, ${primary} 12%, white)`,
    '--ava-primary-strong': `color-mix(in srgb, ${primary} 85%, black)`,
  } as CSSProperties
}
