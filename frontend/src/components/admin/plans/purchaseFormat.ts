import type { AgentPurchaseInfo, PurchasePaymentStatus } from '../../../types/purchase'
import type { AdminIconName } from '../AdminIcon'
import type { StatusTone } from '../ui/StatusBadge'
import { formatBrl, formatDateOnly } from '../payments/paymentFormat'

const integerFormat = new Intl.NumberFormat('pt-BR')

/** Badges da situação do pagamento (histórico e passo 4 do checkout, contracts/ui.md). */
export const PAYMENT_BADGES: Record<PurchasePaymentStatus, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  pending: { label: 'Aguardando pagamento', tone: 'warn', icon: 'clock' },
  paid: { label: 'Paga', tone: 'ok', icon: 'check' },
  refused: { label: 'Recusada', tone: 'err', icon: 'x' },
  refunded: { label: 'Estornada', tone: 'err', icon: 'back' },
  expired: { label: 'Expirada', tone: 'idle', icon: 'clock' },
  canceled: { label: 'Cancelada', tone: 'idle', icon: 'x' },
  review: { label: 'Em revisão', tone: 'orange', icon: 'eye' },
  not_charged: { label: 'Sem cobrança', tone: 'idle', icon: 'card' },
}

/**
 * Feature 035: selo da situação do pagamento. Uma renovação paga que aguarda o fim do período
 * (`scheduledApplyAt`) mostra "Paga, vale a partir de {data}" (design §7).
 */
export const purchasePaymentBadge = (
  purchase: Pick<AgentPurchaseInfo, 'paymentStatus' | 'scheduledApplyAt'>,
): { label: string; tone: StatusTone; icon: AdminIconName } | null => {
  if (purchase.paymentStatus === 'paid' && purchase.scheduledApplyAt) {
    return { label: `Paga, vale a partir de ${formatDateOnly(purchase.scheduledApplyAt)}`, tone: 'ok', icon: 'check' }
  }
  return PAYMENT_BADGES[purchase.paymentStatus] ?? null
}

/** Feature 035: "crédito de R$ 132,66" quando a compra teve crédito proporcional; nulo sem crédito. */
export const purchaseCreditText = (purchase: Pick<AgentPurchaseInfo, 'prorationCredit' | 'currency'>): string | null =>
  purchase.prorationCredit != null && purchase.prorationCredit > 0
    ? `crédito de ${formatBrl(purchase.prorationCredit, purchase.currency)}`
    : null

/**
 * Forma de pagamento da compra no histórico: "PIX", "Boleto", "Cartão •••• 1234", "Cartão" ou nulo.
 * Feature 034: a compra com o cartão salvo (`paidWithSavedCard`) mostra o mesmo "Cartão •••• {final}".
 */
export const purchaseMethodLabel = (
  purchase: Pick<AgentPurchaseInfo, 'paymentMethod' | 'card' | 'paidWithSavedCard'>,
): string | null => {
  switch (purchase.paymentMethod) {
    case 'pix':
      return 'PIX'
    case 'boleto':
      return 'Boleto'
    case 'credit_card':
      return purchase.card?.last4 ? `Cartão •••• ${purchase.card.last4}` : 'Cartão'
    default:
      return null
  }
}

/** "Pagamento de 5.000.000 tokens", "Renovação do plano Pro" ou "Pagamento do plano Business". */
export const purchaseTitleOf = (row: Pick<AgentPurchaseInfo, 'type' | 'tokens' | 'toPlan' | 'fromPlan'>) => {
  if (row.type === 'token_pack') return row.tokens != null ? `Pagamento de ${integerFormat.format(row.tokens)} tokens` : 'Pagamento de tokens'
  const plan = row.toPlan ?? row.fromPlan
  if (row.type === 'renewal') return plan ? `Renovação do plano ${plan}` : 'Renovação do plano'
  return plan ? `Pagamento do plano ${plan}` : 'Pagamento do plano'
}
