import { useEffect } from 'react'
import { minimumPlanFor, usePlanStore } from '../../../stores/usePlanStore'
import type { AgentInfo } from '../../../types/agent'
import type { PlanFeature } from '../../../types/plan'
import { PLAN_FEATURE_PHRASES } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import { ButtonLink } from '../ui/Button'
import { Card } from '../ui/Card'

interface PlanLockProps {
  agent: AgentInfo
  feature: PlanFeature
  /** Troca o título padrão (ex.: a imagem do agente, feature 030). */
  title?: string
  /** Versão em linha, dentro de um cartão, em vez de ocupar o lugar da página. */
  compact?: boolean
}

const capitalize = (text: string) => text.charAt(0).toUpperCase() + text.slice(1)

/**
 * Recurso fora do plano do agente (feature 028, contracts/ui.md): ocupa o lugar do conteúdo da
 * página. "Trocar plano" só para o dono; os membros veem a orientação para pedir ao dono.
 */
const PlanLock = ({ agent, feature, title: customTitle, compact = false }: PlanLockProps) => {
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const required = catalog ? minimumPlanFor(catalog.plans, feature) : null
  const phrase = PLAN_FEATURE_PHRASES[feature]
  const title =
    customTitle ??
    (feature === 'customBranding' && agent.planKey === 'free'
      ? 'O plano Gratuito não permite alterar o nome nem a imagem do agente.'
      : `O plano ${agent.planName || agent.planKey} não inclui ${phrase}.`)
  const requirement = required
    ? `Disponível a partir do plano ${required.name}.`
    : catalog
      ? `${capitalize(phrase)} não está disponível nos planos atuais.`
      : ' '

  if (compact) {
    return (
      <div
        role="group"
        aria-labelledby={`plano-trava-${feature}`}
        className="flex flex-wrap items-center gap-3 rounded-xl border border-ava-100 bg-ava-50 px-4 py-3"
      >
        <span aria-hidden="true" className="grid h-9 w-9 flex-none place-items-center rounded-xl bg-white text-ava-700 ring-1 ring-ava-100">
          <AdminIcon name="lock" className="h-4 w-4" />
        </span>
        <div className="min-w-0 flex-1">
          <p id={`plano-trava-${feature}`} className="m-0 text-[13px] font-semibold text-ink">
            {title}
          </p>
          <p className="m-0 text-[12.5px] text-ink-2">
            {requirement}
            {!agent.isOwner && ' Peça ao dono do agente para trocar o plano.'}
          </p>
        </div>
        {agent.isOwner && (
          <ButtonLink to="/admin/plan" variant="primary" icon="card" size="sm">
            Trocar plano
          </ButtonLink>
        )}
      </div>
    )
  }

  return (
    <Card aria-labelledby={`plano-trava-${feature}`} className="overflow-hidden p-0">
      <div className="flex flex-col items-center gap-3 bg-[linear-gradient(180deg,var(--color-ava-50),#fff_70%)] px-6 py-12 text-center">
        <span aria-hidden="true" className="relative grid h-14 w-14 place-items-center rounded-2xl bg-white text-ava-700 shadow-card ring-1 ring-ava-100">
          <AdminIcon name="lock" className="h-6 w-6" />
        </span>
        <h2 id={`plano-trava-${feature}`} className="m-0 max-w-[520px] font-brand text-[18px] leading-snug font-semibold tracking-[-0.01em] text-ink">
          {title}
        </h2>
        <p className="m-0 text-[13.5px] text-ink-2">
          {required
            ? `Disponível a partir do plano ${required.name}.`
            : catalog
              ? `${capitalize(phrase)} não está disponível nos planos atuais.`
              : ' '}
        </p>
        {agent.isOwner ? (
          <ButtonLink to="/admin/plan" variant="primary" icon="card" className="mt-2">
            Trocar plano
          </ButtonLink>
        ) : (
          <p className="m-0 mt-1 rounded-lg bg-gray-50 px-3 py-2 text-[12.5px] text-ink-3">
            Peça ao dono do agente para trocar o plano.
          </p>
        )}
      </div>
    </Card>
  )
}

export default PlanLock
