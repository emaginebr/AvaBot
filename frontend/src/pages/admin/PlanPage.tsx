import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import AdminIcon from '../../components/admin/AdminIcon'
import CurrentPlanCard from '../../components/admin/plans/CurrentPlanCard'
import CycleToggle from '../../components/admin/plans/CycleToggle'
import PlanChangeSummary from '../../components/admin/plans/PlanChangeSummary'
import PlanPicker from '../../components/admin/plans/PlanPicker'
import {
  CURRENT_PLAN_TITLE_ID,
  CYCLE_LABELS,
  annualDiscountOf,
  formatReferencePrice,
  gainedFeatures,
  planDirection,
} from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import DataTable from '../../components/admin/ui/DataTable'
import type { DataColumn } from '../../components/admin/ui/DataTable'
import PageHeader from '../../components/admin/ui/PageHeader'
import { EmptyState, ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import StatusBadge from '../../components/admin/ui/StatusBadge'
import { cx } from '../../components/admin/ui/cx'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { useAgentStore } from '../../stores/useAgentStore'
import { planNameOf, usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo } from '../../types/agent'
import type { AgentPlanHistoryInfo, BillingCycle } from '../../types/plan'
import { FREE_PLAN_KEY } from '../../types/plan'

const TITLE = 'Plano'
const DESCRIPTION = 'O que o agente pode usar: nome e imagem, canais, Power BI, MCP e tokens do mês.'

const REASON_LABELS: Record<AgentPlanHistoryInfo['reason'], string> = {
  created: 'Criação',
  changed: 'Troca',
  migration: 'Migração',
}

const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

/** Conteúdo da página, remontado (key) a cada troca de agente. */
const PlanContent = ({ agent }: { agent: AgentInfo }) => {
  const { plan, loading, error, preview, change, reload } = useAgentPlan(agent.agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogLoading = usePlanStore((state) => state.loading)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [cycle, setCycle] = useState<BillingCycle | null>(null)
  const [busyKey, setBusyKey] = useState<string | null>(null)
  const [confirm, confirmDialog] = useConfirm()

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  if (loading) return <LoadingState rows={3} rowClassName="h-24" />
  if (error || !plan) return <ErrorState title="Não foi possível carregar o plano." description={error ?? undefined} onRetry={reload} />

  const plans = catalog?.plans
  const viewCycle = cycle ?? plan.billingCycle
  // Plano retirado não está no catálogo: o nome vem da própria resposta do plano.
  const planName = (key: string | null) => (key != null && key === plan.planKey ? plan.planName : planNameOf(plans, key))
  // Recursos do plano atual: os dados do plano (mesmo retirado) ou, na falta deles, os do agente.
  const currentFeatures = plan.plan ?? plans?.find((p) => p.key === plan.planKey) ?? agent.features ?? null

  const handleChoose = async (planKey: string) => {
    if (planKey === plan.planKey && viewCycle === plan.billingCycle) return
    const target = plans?.find((p) => p.key === planKey)
    const targetName = target?.name ?? planKey
    const sameKey = planKey === plan.planKey
    const cycleWord = CYCLE_LABELS[viewCycle].toLowerCase()

    setBusyKey(planKey)
    try {
      const previewResult = await preview(planKey, viewCycle)
      if (!previewResult.sucesso || !previewResult.dados) {
        toast.error(previewResult.mensagem || 'Não foi possível consultar a troca de plano.')
        return
      }
      const lost = previewResult.dados.lostFeatures ?? []
      const gained = target && currentFeatures ? gainedFeatures(currentFeatures, target) : []
      const hasLosses = lost.length > 0
      const ok = await confirm({
        title: `Trocar para o plano ${targetName}${sameKey ? ` (${cycleWord})` : ''}?`,
        message: (
          <PlanChangeSummary
            lost={lost}
            gained={gained}
            toFree={planKey === FREE_PLAN_KEY}
            fromTokens={plan.plan ? plan.plan.monthlyTokens : null}
            newMonthlyTokens={previewResult.dados.newMonthlyTokens}
            monthlyRemainingAfter={previewResult.dados.monthlyRemainingAfter}
            referencePrice={target ? formatReferencePrice(target, viewCycle) : '—'}
          />
        ),
        confirmLabel: sameKey ? `Mudar para ${cycleWord}` : `Trocar para ${targetName}`,
        tone: hasLosses ? 'danger' : 'primary',
        icon: 'card',
        iconTone: hasLosses ? undefined : 'ava',
      })
      if (!ok) return

      const result = await change(planKey, viewCycle, true)
      if (result.sucesso && result.dados) {
        toast.success(`Plano alterado para ${result.dados.planName || targetName}.`)
        setCycle(null)
        // As travas (menu, Telegram, WhatsApp, Power BI, MCP) dependem do agente selecionado.
        await loadAgents()
        // Leitores de tela ouvem o plano novo.
        document.getElementById(CURRENT_PLAN_TITLE_ID)?.focus()
      } else {
        toast.error(result.mensagem || 'Não foi possível trocar o plano.')
      }
    } finally {
      setBusyKey(null)
    }
  }

  const historyColumns: DataColumn<AgentPlanHistoryInfo>[] = [
    {
      key: 'date',
      header: 'Data',
      kind: 'main',
      cell: (row) => <span className="font-ui-mono tabular-nums">{formatDateTime(row.createdAt)}</span>,
    },
    {
      key: 'from',
      header: 'De',
      cell: (row) => (row.fromPlanKey ? planName(row.fromPlanKey) : <StatusBadge tone="idle" label={REASON_LABELS[row.reason]} />),
    },
    {
      key: 'to',
      header: 'Para',
      cell: (row) => {
        const direction = planDirection(plans, row.fromPlanKey, row.toPlanKey)
        return (
          <span className="inline-flex items-center gap-1.5">
            {direction && (
              <AdminIcon name={direction} className={cx('h-3.5 w-3.5', direction === 'up' ? 'text-ok' : 'text-warn')} />
            )}
            <b className="font-semibold">{planName(row.toPlanKey)}</b>
            {direction && <span className="sr-only">{direction === 'up' ? ' (subiu)' : ' (desceu)'}</span>}
          </span>
        )
      },
    },
    { key: 'cycle', header: 'Ciclo', cell: (row) => CYCLE_LABELS[row.billingCycle] ?? row.billingCycle },
    {
      key: 'by',
      header: 'Por',
      cell: (row) => row.changedBy ?? <span className="text-ink-3">{row.reason === 'migration' ? 'Sistema' : '—'}</span>,
    },
  ]

  return (
    <div className="flex flex-col gap-5">
      <CurrentPlanCard plan={plan} agentFeatures={agent.features ?? null} catalog={plans} />

      <Card as="section" aria-labelledby="plano-trocar-titulo">
        <CardHeader
          titleId="plano-trocar-titulo"
          icon="card"
          title={plan.canChange ? 'Trocar plano' : 'Planos disponíveis'}
          subtitle={
            plan.canChange
              ? 'Compare e escolha. A troca vale na hora; recursos que saem do plano são desligados e as configurações ficam guardadas.'
              : 'Compare o que cada plano inclui.'
          }
          actions={
            catalog ? <CycleToggle cycle={viewCycle} onChange={setCycle} discount={annualDiscountOf(catalog.plans)} /> : undefined
          }
        />
        <div className="flex flex-col gap-3.5">
          {!plan.canChange && (
            <Alert tone="info" icon="lock">
              Só o dono do agente pode trocar o plano. Peça ao dono se este agente precisar de outro plano.
            </Alert>
          )}
          {!plan.planActive && (
            <Alert tone="warn">
              O plano <b className="font-semibold">{plan.planName}</b> não está mais no catálogo, por isso não aparece abaixo.
            </Alert>
          )}
          {catalogLoading && !catalog ? (
            <LoadingState label="Carregando planos…" rows={2} rowClassName="h-28" />
          ) : !catalog ? (
            <ErrorState
              title="Não foi possível carregar os planos."
              description={catalogError ?? undefined}
              onRetry={() => loadCatalog(true)}
            />
          ) : (
            <PlanPicker
              plans={catalog.plans}
              cycle={viewCycle}
              mode={plan.canChange ? 'change' : 'readonly'}
              current={
                plan.planActive && currentFeatures
                  ? { planKey: plan.planKey, billingCycle: plan.billingCycle, features: currentFeatures }
                  : null
              }
              onChoose={handleChoose}
              busyKey={busyKey}
              label="Planos"
            />
          )}
        </div>
      </Card>

      <Card as="section" aria-labelledby="plano-historico-titulo">
        <CardHeader titleId="plano-historico-titulo" icon="clock" title="Histórico" subtitle="Escolhas e trocas de plano do agente." />
        {plan.history.length === 0 ? (
          <EmptyState icon="clock" title="Nenhuma troca registrada" />
        ) : (
          <DataTable
            columns={historyColumns}
            rows={plan.history}
            rowKey={(row) => `${row.createdAt}|${row.toPlanKey}|${row.fromPlanKey ?? ''}`}
            caption="Histórico de planos"
          />
        )}
      </Card>

      {confirmDialog}
    </div>
  )
}

const PlanPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={TITLE} description={DESCRIPTION} />
        <NoAgentState purpose="ver e trocar o plano" />
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent.name} title={TITLE} description={DESCRIPTION} />
      <PlanContent key={selectedAgent.agentId} agent={selectedAgent} />
    </div>
  )
}

export default PlanPage
