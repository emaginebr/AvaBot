import { useState } from 'react'
import { useLocation } from 'react-router-dom'
import { useAgentPlan } from '../../../hooks/useAgentPlan'
import type { AgentPlanInfo } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import { CHECKOUT_PARAM_PURCHASE, CHECKOUT_PATH, checkoutUrl } from '../payments/checkout/checkoutParams'
import { formatDateOnly } from '../payments/paymentFormat'
import { ButtonLink } from '../ui/Button'
import { formatDate } from './planFormat'

interface FrozenPlanBannerViewProps {
  planName: string
  /** Já formatado ("08/01/2027"). */
  expiresOn: string
  isOwner: boolean
  /** Destino do "Pagar agora"; nulo esconde o botão (ex.: já no checkout da própria cobrança). */
  payHref: string | null
}

/** Faixa de conta congelada (design/spec.md §5): região rotulada, sem role="alert" e sem "x". */
export const FrozenPlanBannerView = ({ planName, expiresOn, isOwner, payHref }: FrozenPlanBannerViewProps) => (
  <section aria-labelledby="plano-congelado-titulo" className="border-b border-err-line bg-err-bg text-[#8a1a12]">
    <div className="flex w-full max-w-[1440px] flex-wrap items-center gap-x-4 gap-y-2.5 px-4 py-3 sm:px-8">
      <span aria-hidden="true" className="grid h-8 w-8 flex-none place-items-center rounded-[10px] bg-white text-err">
        <AdminIcon name="power" className="h-[18px] w-[18px]" />
      </span>
      <p className="m-0 min-w-0 flex-[1_1_420px] text-[13.5px] leading-[1.5]">
        <strong id="plano-congelado-titulo" className="font-semibold">
          O plano {planName} venceu em {expiresOn}.
        </strong>{' '}
        O agente está pausado e não responde em nenhum canal. Pague para reativar: configuração, base de conhecimento e
        tokens comprados continuam guardados.
      </p>
      {isOwner ? (
        payHref && (
          <ButtonLink to={payHref} variant="primary" size="sm" icon="card" className="max-sm:w-full">
            Pagar agora
          </ButtonLink>
        )
      ) : (
        <p className="m-0 inline-flex items-center gap-1.5 text-[12.5px] font-medium max-sm:w-full">
          <AdminIcon name="lock" className="h-3.5 w-3.5" />
          Peça ao dono do agente para pagar o plano.
        </p>
      )}
    </div>
  </section>
)

/** Checkout da cobrança em aberto ou, sem ela, a página de plano. */
const payHrefOf = (plan: AgentPlanInfo, agentId: number) =>
  plan.pendingPurchaseId != null
    ? checkoutUrl({
        compra: plan.pendingPurchaseId,
        agente: agentId,
        tipo: 'assinatura',
        plano: plan.planKey,
        ciclo: plan.billingCycle,
        origem: 'plano',
      })
    : '/admin/plan'

interface LastPlan {
  agentId: number
  plan: AgentPlanInfo
}

/**
 * Aviso de conta congelada do agente selecionado (feature 033), no topo de todas as páginas do
 * agente. Montado com `key={agentId}` no `AdminLayout`. Com a conta congelada, o plano é relido a
 * cada navegação, para o aviso sumir depois do pagamento; o último plano fica na tela durante a
 * recarga (sem piscar).
 */
const FrozenPlanBanner = ({ agentId }: { agentId: number }) => {
  const location = useLocation()
  const { plan, reload } = useAgentPlan(agentId)
  const [last, setLast] = useState<LastPlan | null>(null)
  const here = `${location.pathname}${location.search}`
  const [seenAt, setSeenAt] = useState(here)

  if (plan && last?.plan !== plan) setLast({ agentId, plan })
  const shown = plan ?? (last?.agentId === agentId ? last.plan : null)

  if (here !== seenAt) {
    setSeenAt(here)
    if (shown?.frozen) reload()
  }

  if (!shown?.frozen) return null

  const expiresOn = shown.expiresOn ? formatDateOnly(shown.expiresOn) : formatDate(shown.renewsAt)
  // No checkout da própria cobrança, o usuário já está pagando: fica só o texto.
  const payingThis =
    location.pathname === CHECKOUT_PATH &&
    shown.pendingPurchaseId != null &&
    new URLSearchParams(location.search).get(CHECKOUT_PARAM_PURCHASE) === String(shown.pendingPurchaseId)

  return (
    <FrozenPlanBannerView
      planName={shown.planName}
      expiresOn={expiresOn}
      isOwner={shown.canChange}
      payHref={payingThis ? null : payHrefOf(shown, agentId)}
    />
  )
}

export default FrozenPlanBanner
