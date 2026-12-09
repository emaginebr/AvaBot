import type { BillingCycle } from '../types/plan'

/**
 * Feature 036 (research R6): plano escolhido na página principal, lembrado até o wizard do primeiro
 * agente. Fica no `localStorage` porque a confirmação do e-mail pode acontecer em outra visita. É só
 * uma preferência: o preço vem sempre do catálogo (`GET /plans`).
 */
export const SIGNUP_PLAN_STORAGE_KEY = 'avabot.signupPlan'

/** Validade do plano lembrado. */
export const SIGNUP_PLAN_TTL_MS = 7 * 24 * 60 * 60 * 1000

export interface SignupPlan {
  planKey: string
  billingCycle: BillingCycle
  /** ISO 8601. */
  savedAt: string
}

const isCycle = (value: unknown): value is BillingCycle => value === 'monthly' || value === 'annual'

/** Grava (ou substitui) o plano escolhido. */
export const saveSignupPlan = (planKey: string, billingCycle: BillingCycle): void => {
  const value: SignupPlan = { planKey, billingCycle, savedAt: new Date().toISOString() }
  try {
    localStorage.setItem(SIGNUP_PLAN_STORAGE_KEY, JSON.stringify(value))
  } catch {
    // Armazenamento indisponível (modo privado): o fluxo segue sem o plano lembrado.
  }
}

/** Apaga o plano lembrado (fim do wizard ou plano vencido). */
export const clearSignupPlan = (): void => {
  try {
    localStorage.removeItem(SIGNUP_PLAN_STORAGE_KEY)
  } catch {
    // Nada a fazer.
  }
}

/** Plano lembrado, ou null se não houver, estiver ilegível ou tiver mais de 7 dias (nesse caso é apagado). */
export const readSignupPlan = (now: number = Date.now()): SignupPlan | null => {
  let raw: string | null = null
  try {
    raw = localStorage.getItem(SIGNUP_PLAN_STORAGE_KEY)
  } catch {
    return null
  }
  if (!raw) return null

  try {
    const parsed = JSON.parse(raw) as Partial<SignupPlan>
    const savedAt = typeof parsed.savedAt === 'string' ? Date.parse(parsed.savedAt) : Number.NaN
    if (typeof parsed.planKey !== 'string' || !parsed.planKey || !isCycle(parsed.billingCycle) || Number.isNaN(savedAt)) {
      clearSignupPlan()
      return null
    }
    if (now - savedAt > SIGNUP_PLAN_TTL_MS) {
      clearSignupPlan()
      return null
    }
    return { planKey: parsed.planKey, billingCycle: parsed.billingCycle, savedAt: parsed.savedAt as string }
  } catch {
    clearSignupPlan()
    return null
  }
}
