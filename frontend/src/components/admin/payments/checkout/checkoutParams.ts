import type { TokenPackPriceInfo } from '../../../../types/payment'
import type { BillingCycle } from '../../../../types/plan'
import type { AgentPurchaseInfo } from '../../../../types/purchase'
import { formatBrl, formatUsd } from '../paymentFormat'

/**
 * Checkout em página (feature 032, design/plan-wizard/spec.md §2). O estado mínimo do wizard fica
 * na URL; dados do cartão, CPF/CNPJ e a confirmação de perda de recursos nunca vão para cá.
 */
export const CHECKOUT_PATH = '/admin/plan/checkout'
export const CHANGE_CARD_PATH = '/admin/plan/cartao'

export const CHECKOUT_PARAM_TYPE = 'tipo'
export const CHECKOUT_PARAM_AGENT = 'agente'
export const CHECKOUT_PARAM_PLAN = 'plano'
export const CHECKOUT_PARAM_CYCLE = 'ciclo'
export const CHECKOUT_PARAM_TOKENS = 'tokens'
export const CHECKOUT_PARAM_PURCHASE = 'compra'
export const CHECKOUT_PARAM_ACTION = 'acao'
export const CHECKOUT_PARAM_STEP = 'passo'
export const CHECKOUT_PARAM_ORIGIN = 'origem'

export type CheckoutType = 'assinatura' | 'tokens'
/**
 * Passos com URL própria (o passo 4 é o `compra`). Feature 035: `confirmar` é o passo 2 de 2 das
 * trocas sem cobrança agora (downgrade, troca para mensal e cancelamento).
 */
export type CheckoutUrlStep = 'plano' | 'pacote' | 'pagador' | 'forma' | 'confirmar'
/** Feature 036: `primeiro-agente` é a etapa 3 do wizard "Crie seu agente" (`/admin/comecar`). */
export type CheckoutOrigin = 'plano' | 'ia' | 'tokens' | 'compras' | 'agente-novo' | 'primeiro-agente'

const TYPES: readonly CheckoutType[] = ['assinatura', 'tokens']
const STEPS: readonly CheckoutUrlStep[] = ['plano', 'pacote', 'pagador', 'forma', 'confirmar']
/** Lista fechada: `origem` nunca é uma URL livre. */
export const CHECKOUT_ORIGINS: readonly CheckoutOrigin[] = ['plano', 'ia', 'tokens', 'compras', 'agente-novo', 'primeiro-agente']

export interface CheckoutUrlOptions {
  tipo?: CheckoutType | null
  agente: number
  plano?: string | null
  ciclo?: BillingCycle | null
  tokens?: number | null
  compra?: number | null
  acao?: 'cancelar' | null
  passo?: CheckoutUrlStep | null
  origem?: CheckoutOrigin | null
}

/** Monta a URL do checkout. Os pontos de entrada usam só este helper. */
export const checkoutUrl = (options: CheckoutUrlOptions) => `${CHECKOUT_PATH}?${checkoutSearch(options)}`

/** Só a query (sem "?"), na ordem fixa dos parâmetros. */
export const checkoutSearch = (options: CheckoutUrlOptions) => {
  const params = new URLSearchParams()
  if (options.tipo) params.set(CHECKOUT_PARAM_TYPE, options.tipo)
  params.set(CHECKOUT_PARAM_AGENT, String(options.agente))
  if (options.plano) params.set(CHECKOUT_PARAM_PLAN, options.plano)
  if (options.ciclo) params.set(CHECKOUT_PARAM_CYCLE, options.ciclo)
  if (options.tokens != null) params.set(CHECKOUT_PARAM_TOKENS, String(options.tokens))
  if (options.compra != null) params.set(CHECKOUT_PARAM_PURCHASE, String(options.compra))
  if (options.acao) params.set(CHECKOUT_PARAM_ACTION, options.acao)
  if (options.passo) params.set(CHECKOUT_PARAM_STEP, options.passo)
  if (options.origem && options.origem !== 'plano') params.set(CHECKOUT_PARAM_ORIGIN, options.origem)
  return params.toString()
}

/** h2 do passo atual: recebe o foco a cada troca de passo (spec §9). */
export const CHECKOUT_STEP_TITLE_ID = 'checkout-passo-titulo'
/** Contêiner das etapas: alvo da rolagem ao trocar de passo. */
export const CHECKOUT_STEPPER_ID = 'checkout-etapas'

/** id do título de uma forma no seletor (o bloco do conteúdo da forma usa como aria-labelledby). */
export const methodTitleId = (method: string) => `checkout-forma-${method}-titulo`

/** Cotação fixa do pacote: preço em R$ ÷ preço em US$. */
export const exchangeRateOf = (price: TokenPackPriceInfo) => Math.round((price.priceBrl / price.priceUsd) * 100) / 100

/** "US$ 4,50 × cotação R$ 5,50". */
export const exchangeNoteOf = (price: TokenPackPriceInfo | undefined) =>
  price && price.priceUsd > 0 ? `${formatUsd(price.priceUsd)} × cotação ${formatBrl(exchangeRateOf(price))}` : null

/** "/admin/plan/cartao?agente=12". */
export const changeCardUrl = (agentId: number) => `${CHANGE_CARD_PATH}?${CHECKOUT_PARAM_AGENT}=${agentId}`

export interface CheckoutParams {
  tipo: CheckoutType | null
  agentId: number | null
  planKey: string | null
  cycle: BillingCycle
  tokens: number | null
  purchaseId: number | null
  cancelAction: boolean
  step: CheckoutUrlStep | null
  origin: CheckoutOrigin
}

/** Inteiro positivo ou null. */
const positiveInt = (value: string | null): number | null => {
  if (!value || !/^\d+$/.test(value)) return null
  const n = Number(value)
  return Number.isSafeInteger(n) && n > 0 ? n : null
}

const oneOf = <T extends string>(list: readonly T[], value: string | null): T | null =>
  value != null && (list as readonly string[]).includes(value) ? (value as T) : null

export const parseCheckoutParams = (search: URLSearchParams): CheckoutParams => ({
  tipo: oneOf(TYPES, search.get(CHECKOUT_PARAM_TYPE)),
  agentId: positiveInt(search.get(CHECKOUT_PARAM_AGENT)),
  planKey: search.get(CHECKOUT_PARAM_PLAN)?.trim() || null,
  cycle: search.get(CHECKOUT_PARAM_CYCLE) === 'annual' ? 'annual' : 'monthly',
  tokens: positiveInt(search.get(CHECKOUT_PARAM_TOKENS)),
  purchaseId: positiveInt(search.get(CHECKOUT_PARAM_PURCHASE)),
  cancelAction: search.get(CHECKOUT_PARAM_ACTION) === 'cancelar',
  step: oneOf(STEPS, search.get(CHECKOUT_PARAM_STEP)),
  origin: oneOf(CHECKOUT_ORIGINS, search.get(CHECKOUT_PARAM_ORIGIN)) ?? 'plano',
})

interface OriginTarget {
  /** `backTo` do `PageHeader`. */
  back: { to: string; label: string }
  /** Botão final ("Concluir") e "Pagar depois". */
  done: { to: string; label: string }
}

/** Destinos de "Voltar" e "Concluir" por `origem` (spec §2.2). */
export const ORIGIN_TARGETS: Record<CheckoutOrigin, OriginTarget> = {
  plano: { back: { to: '/admin/plan', label: 'Plano' }, done: { to: '/admin/plan', label: 'Voltar para o plano' } },
  ia: {
    back: { to: '/admin/ai-models', label: 'Modelos de IA' },
    done: { to: '/admin/ai-models', label: 'Voltar para Modelos de IA' },
  },
  // Feature 033: compra de tokens pela página "Tokens de IA".
  tokens: {
    back: { to: '/admin/tokens', label: 'Tokens de IA' },
    done: { to: '/admin/tokens', label: 'Voltar para Tokens de IA' },
  },
  compras: { back: { to: '/admin/purchases', label: 'Compras' }, done: { to: '/admin/purchases', label: 'Voltar para Compras' } },
  'agente-novo': { back: { to: '/admin/plan', label: 'Plano' }, done: { to: '/admin', label: 'Ir para o painel do agente' } },
  // Feature 036: o "Voltar" do 1º passo volta à etapa 2 do wizard; o fim vai ao painel.
  'primeiro-agente': {
    back: { to: '/admin/comecar?etapa=plano', label: 'Voltar aos planos' },
    done: { to: '/admin', label: 'Ir para o painel' },
  },
}

/**
 * URL do passo 4 para uma compra do histórico ("Ver PIX", "Ver boleto", "Cancelar"), com o tipo, o
 * plano e o ciclo (ou os tokens) da linha, para o "Começar de novo".
 */
export const purchaseCheckoutUrl = (
  row: AgentPurchaseInfo,
  planKeyOf: (name: string | null) => string | null,
  origem: CheckoutOrigin,
  cancel = false,
) =>
  checkoutUrl(
    row.type === 'token_pack'
      ? { tipo: 'tokens', agente: row.agentId, tokens: row.tokens, compra: row.agentPurchaseId, acao: cancel ? 'cancelar' : null, origem }
      : {
          tipo: 'assinatura',
          agente: row.agentId,
          plano: planKeyOf(row.toPlan ?? row.fromPlan),
          ciclo: row.billingCycle,
          compra: row.agentPurchaseId,
          acao: cancel ? 'cancelar' : null,
          origem,
        },
  )
