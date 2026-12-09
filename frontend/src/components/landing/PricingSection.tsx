import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import CycleToggle from '../admin/plans/CycleToggle'
import { annualDiscountOf } from '../admin/plans/planFormat'
import PlanCards from '../plans/PlanCards'
import type { PlanCardsStatus } from '../plans/PlanCards'
import { saveSignupPlan } from '../../lib/signupPlan'
import { useAgentStore } from '../../stores/useAgentStore'
import { useAuthStore } from '../../stores/useAuthStore'
import { usePlanStore } from '../../stores/usePlanStore'
import type { BillingCycle } from '../../types/plan'

const TITLE_ID = 'precos-titulo'

/** Destino do visitante: o cadastro com o plano escolhido (só para o visual do cadastro). */
const registerUrlFor =(planKey: string, cycle: BillingCycle) =>
  `/register?${new URLSearchParams({ plano: planKey, ciclo: cycle }).toString()}`

/**
 * Seção "Preços" da página principal (feature 036, contracts/ui.md). Lê o catálogo de `GET /plans`;
 * "Começar com {Plano}" grava o `avabot.signupPlan` e leva ao cadastro (visitante), ao wizard do
 * primeiro agente (logado sem agente) ou à página Plano (logado com agente).
 */
const PricingSection = () => {
  const navigate = useNavigate()
  const catalog = usePlanStore((state) => state.catalog)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [cycle, setCycle] = useState<BillingCycle>('monthly')
  const [starting, setStarting] = useState(false)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const plans = catalog?.plans
  const status: PlanCardsStatus = catalog ? 'ready' : catalogError ? 'error' : 'loading'

  const handleStart = async (planKey: string) => {
    if (starting) return
    saveSignupPlan(planKey, cycle)
    if (!isAuthenticated) {
      navigate(registerUrlFor(planKey, cycle))
      return
    }
    // Logado: sem agente vai ao wizard; com agente, à página Plano.
    setStarting(true)
    try {
      await loadAgents()
      const { agents, error } = useAgentStore.getState()
      navigate(!error && agents.length === 0 ? '/admin/comecar' : '/admin/plan')
    } finally {
      setStarting(false)
    }
  }

  return (
    <section
      id="precos"
      aria-labelledby={TITLE_ID}
      className="scroll-mt-16 border-t border-gray-100 bg-gradient-to-b from-ava-50/50 to-white"
    >
      <div className="mx-auto max-w-6xl px-5 py-8 md:px-6 md:py-10">
        <div className="mb-3 flex flex-wrap items-end justify-between gap-x-4 gap-y-3 md:mb-4">
          <h2 id={TITLE_ID} className="font-display text-[28px] leading-[1.08] tracking-tight text-gray-900 md:text-[40px]">
            Comece grátis. Cresça quando quiser.
          </h2>
          {plans && plans.length > 0 && (
            <div className="font-ui">
              <CycleToggle cycle={cycle} onChange={setCycle} discount={annualDiscountOf(plans)} discountLabel="long" />
            </div>
          )}
        </div>

        <PlanCards
          plans={plans}
          status={status}
          onRetry={() => loadCatalog(true)}
          cycle={cycle}
          mode="start"
          onStart={(planKey) => void handleStart(planKey)}
          startHrefOf={(planKey) => registerUrlFor(planKey, cycle)}
          labelledBy={TITLE_ID}
          idPrefix="lp"
        />
      </div>
    </section>
  )
}

export default PricingSection
