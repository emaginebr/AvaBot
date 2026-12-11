import type {
  AgentSubscriptionInfo,
  BillingProfileInfo,
  BillingProfileUpdateInfo,
  CardSummaryInfo,
  PaymentCheckoutInfo,
  PaymentInfo,
  PaymentResult,
  SavedCardInfo,
  SubscriptionCardResultInfo,
  SubscriptionCardUpdateInfo,
  SubscriptionCheckoutInfo,
  SubscriptionConflictInfo,
  TokenPackPurchaseInfo,
} from '../types/payment'
import type { BillingCycle } from '../types/plan'
import type { Result } from '../types/result'
import { AuthService } from './AuthService'

const getApiUrl = () => import.meta.env.VITE_API_URL

const NETWORK_ERROR = 'Não foi possível falar com o servidor. Confira a conexão e tente de novo.'

/**
 * Log permitido neste service: só a operação e o status. Nunca o corpo da requisição, o corpo da
 * resposta nem o erro bruto, porque várias chamadas levam os dados do cartão (research R4).
 */
const logFailure = (action: string, status: number | string) => {
  console.warn(`[PaymentService] ${action} falhou (${status})`)
}

const failure = <T>(httpStatus: number, mensagem: string, erros: string[] = [], dados: T = null as T): PaymentResult<T> => ({
  sucesso: false,
  mensagem,
  erros,
  dados,
  httpStatus,
})

/**
 * Envelope `Result` com o status HTTP. Nos erros, `dados` é preservado: o 409 dos tokens traz o
 * checkout pendente e o 409 da assinatura traz `pendingPurchaseId` ou `lostFeatures`.
 */
const parseResult = async <T>(response: Response, action: string): Promise<PaymentResult<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    logFailure(action, 401)
    return failure<T>(401, 'Sessão expirada')
  }

  let data: Result<T> | null = null
  try {
    data = await response.json()
  } catch {
    // resposta sem JSON
  }

  if (!response.ok) {
    logFailure(action, response.status)
    return failure<T>(
      response.status,
      data?.mensagem || `Erro ${response.status}: ${response.statusText}`,
      data?.erros ?? [],
      (data?.dados ?? null) as T,
    )
  }

  if (!data) {
    logFailure(action, 'resposta inválida')
    return failure<T>(response.status, 'Resposta inválida do servidor')
  }
  return { ...data, httpStatus: response.status }
}

/** fetch + parse; uma falha de rede vira resultado, sem logar o erro bruto. */
const request = async <T>(action: string, path: string, init: RequestInit = {}): Promise<PaymentResult<T>> => {
  let response: Response
  try {
    response = await fetch(`${getApiUrl()}${path}`, { ...init, headers: AuthService.getAuthHeaders() })
  } catch {
    logFailure(action, 'rede')
    return failure<T>(0, NETWORK_ERROR)
  }
  return parseResult<T>(response, action)
}

/** Feature 032: pagamentos pelo provedor de pagamentos (contracts/api.md). */
export const PaymentService = {
  /**
   * Feature 038: PDF do boleto servido pela própria API (sem link externo). Lança `Error` com a
   * mensagem da API: 400 compra sem boleto, 404 fora do alcance, 503 boleto indisponível.
   */
  downloadBoleto: async (purchaseId: number): Promise<Blob> => {
    const action = 'downloadBoleto'
    let response: Response
    try {
      response = await fetch(`${getApiUrl()}/purchases/${purchaseId}/boleto`, { headers: AuthService.getAuthHeaders() })
    } catch {
      logFailure(action, 'rede')
      throw new Error(NETWORK_ERROR)
    }

    if (AuthService.handleUnauthorized(response)) {
      logFailure(action, 401)
      throw new Error('Sessão expirada')
    }

    if (!response.ok) {
      logFailure(action, response.status)
      let data: Result<unknown> | null = null
      try {
        data = await response.json()
      } catch {
        // resposta sem JSON
      }
      throw new Error(data?.mensagem || data?.erros?.[0] || `Erro ${response.status}: ${response.statusText}`)
    }

    return response.blob()
  },

  getBillingProfile: (): Promise<PaymentResult<BillingProfileInfo>> =>
    request<BillingProfileInfo>('getBillingProfile', '/me/billing-profile'),

  /** 400 "Informe um CPF ou CNPJ válido." */
  updateBillingProfile: (info: BillingProfileUpdateInfo): Promise<PaymentResult<BillingProfileInfo>> =>
    request<BillingProfileInfo>('updateBillingProfile', '/me/billing-profile', { method: 'PUT', body: JSON.stringify(info) }),

  /** Situação atualizada da compra, com o PIX ou o boleto lidos na hora (membros). */
  getPayment: (purchaseId: number): Promise<PaymentResult<PaymentCheckoutInfo>> =>
    request<PaymentCheckoutInfo>('getPayment', `/purchases/${purchaseId}/payment`),

  /** Só o dono e só compras pendentes. */
  cancelPayment: (purchaseId: number): Promise<PaymentResult<PaymentCheckoutInfo>> =>
    request<PaymentCheckoutInfo>('cancelPayment', `/purchases/${purchaseId}/cancel`, { method: 'POST' }),

  /**
   * 201 com o checkout; 402 cartão recusado; 409 com o checkout pendente do mesmo pacote;
   * 503 pagamento desligado ou provedor de pagamentos indisponível.
   */
  buyTokens: (agentId: number, tokens: number, payment: PaymentInfo): Promise<PaymentResult<PaymentCheckoutInfo>> => {
    const body: TokenPackPurchaseInfo = { tokens, payment }
    return request<PaymentCheckoutInfo>('buyTokens', `/agents/${agentId}/token-packs`, {
      method: 'POST',
      body: JSON.stringify(body),
    })
  },

  getSubscription: (agentId: number): Promise<PaymentResult<AgentSubscriptionInfo>> =>
    request<AgentSubscriptionInfo>('getSubscription', `/agents/${agentId}/subscription`),

  /**
   * 201 com o checkout; 402 cartão recusado; 409 com `pendingPurchaseId` ou `lostFeatures`
   * (sem `confirm`); 503 pagamento desligado.
   */
  subscribe: (
    agentId: number,
    planKey: string,
    billingCycle: BillingCycle,
    confirm: boolean,
    payment: PaymentInfo,
  ): Promise<PaymentResult<PaymentCheckoutInfo | SubscriptionConflictInfo>> => {
    const body: SubscriptionCheckoutInfo = { planKey, billingCycle, confirm, payment }
    return request<PaymentCheckoutInfo | SubscriptionConflictInfo>('subscribe', `/agents/${agentId}/subscription`, {
      method: 'POST',
      body: JSON.stringify(body),
    })
  },

  /** O plano continua até `endsAt`. */
  cancelSubscription: (agentId: number): Promise<PaymentResult<AgentSubscriptionInfo>> =>
    request<AgentSubscriptionInfo>('cancelSubscription', `/agents/${agentId}/subscription`, { method: 'DELETE' }),

  /** Feature 034: cartão salvo da conta (bandeira, final e data); `dados` nulo sem cartão. */
  getSavedCard: (): Promise<PaymentResult<SavedCardInfo | null>> =>
    request<SavedCardInfo | null>('getSavedCard', '/me/saved-card'),

  /** Feature 034: remove o cartão salvo (200 "Cartão removido.", mesmo sem cartão). */
  deleteSavedCard: (): Promise<PaymentResult<null>> => request<null>('deleteSavedCard', '/me/saved-card', { method: 'DELETE' }),

  /**
   * Troca o cartão das próximas cobranças (cartão novo ou `useSavedCard`); devolve a bandeira, o final
   * e, com `saveCard`, `cardSaved`/`cardSavedMessage`. 402 recusado; 400 `saved_card_unavailable`.
   */
  updateSubscriptionCard: async (agentId: number, info: SubscriptionCardUpdateInfo): Promise<PaymentResult<CardSummaryInfo>> => {
    const result = await request<SubscriptionCardResultInfo>('updateSubscriptionCard', `/agents/${agentId}/subscription/card`, {
      method: 'PUT',
      body: JSON.stringify(info),
    })
    // 200 com { card: { brand, last4, cardSaved?, cardSavedMessage? } }; nos erros, `dados` vem nulo.
    return { ...result, dados: (result.sucesso ? (result.dados?.card ?? null) : null) as CardSummaryInfo }
  },
}
