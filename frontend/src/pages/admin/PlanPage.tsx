import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import PlanCards from '../../components/admin/plans/PlanCards'
import { CYCLE_LABELS, formatDate, formatPlanTokens } from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import DataTable from '../../components/admin/ui/DataTable'
import type { DataColumn } from '../../components/admin/ui/DataTable'
import KeyValueList from '../../components/admin/ui/KeyValueList'
import PageHeader from '../../components/admin/ui/PageHeader'
import { EmptyState, ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import StatusBadge from '../../components/admin/ui/StatusBadge'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { useAgentStore } from '../../stores/useAgentStore'
import { planNameOf, usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo } from '../../types/agent'
import type { AgentPlanHistoryInfo, BillingCycle, PlanFeature } from '../../types/plan'
import { DEFAULT_AGENT_NAME, FREE_PLAN_KEY, PLAN_FEATURE_LABELS } from '../../types/plan'

const TITLE = 'Plano'
const DESCRIPTION = 'O que o agente pode usar: nome e imagem, canais, Power BI, MCP e tokens do mês.'

const REASON_LABELS: Record<AgentPlanHistoryInfo['reason'], string> = {
  created: 'Criação',
  changed: 'Troca',
  migration: 'Migração',
}

const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

const joinLabels = (features: PlanFeature[]) => {
  const labels = features.map((feature) => PLAN_FEATURE_LABELS[feature])
  return labels.length <= 1 ? labels.join('') : `${labels.slice(0, -1).join(', ')} e ${labels[labels.length - 1]}`
}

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
  const planName = (key: string | null) => planNameOf(plans, key)

  const handleSelect = async (planKey: string) => {
    if (planKey === plan.planKey && viewCycle === plan.billingCycle) return
    const target = plans?.find((p) => p.key === planKey)
    const targetName = target?.name ?? planKey
    const cycleNote = planKey === plan.planKey ? ` (${CYCLE_LABELS[viewCycle].toLowerCase()})` : ''

    setBusyKey(planKey)
    try {
      const previewResult = await preview(planKey, viewCycle)
      if (!previewResult.sucesso || !previewResult.dados) {
        toast.error(previewResult.mensagem || 'Não foi possível consultar a troca de plano.')
        return
      }
      const lost = previewResult.dados.lostFeatures ?? []
      const toFree = planKey === FREE_PLAN_KEY
      const ok = await confirm(
        lost.length > 0
          ? {
              title: `Trocar para o plano ${targetName}${cycleNote}?`,
              message: (
                <span className="flex flex-col gap-2">
                  <span>
                    Serão desligados: <b className="font-semibold text-ink">{joinLabels(lost)}</b>. As configurações ficam
                    guardadas e voltam se você mudar de plano de novo.
                  </span>
                  {toFree && (
                    <span>
                      O agente passará a se chamar {DEFAULT_AGENT_NAME}, com a imagem padrão.
                    </span>
                  )}
                  <span className="text-ink-3">
                    Tokens do mês no plano novo: {formatPlanTokens(previewResult.dados.newMonthlyTokens).toLowerCase()}.
                  </span>
                </span>
              ),
              confirmLabel: 'Trocar plano',
              tone: 'danger',
              icon: 'card',
            }
          : {
              title: `Trocar para o plano ${targetName}${cycleNote}?`,
              message: (
                <span className="flex flex-col gap-2">
                  {toFree && <span>O agente passará a se chamar {DEFAULT_AGENT_NAME}, com a imagem padrão.</span>}
                  <span>
                    Tokens do mês no plano novo: {formatPlanTokens(previewResult.dados.newMonthlyTokens).toLowerCase()}. Nesta
                    fase não há cobrança.
                  </span>
                </span>
              ),
              confirmLabel: 'Trocar plano',
              tone: 'primary',
              icon: 'card',
              iconTone: 'ava',
            },
      )
      if (!ok) return

      const result = await change(planKey, viewCycle, true)
      if (result.sucesso && result.dados) {
        toast.success(`Plano alterado para ${result.dados.planName || targetName}.`)
        setCycle(null)
        // As travas (menu, Telegram, WhatsApp, Power BI, MCP) dependem do agente selecionado.
        await loadAgents()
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
      cell: (row) => (row.fromPlanKey ? planName(row.fromPlanKey) : <span className="text-ink-3">{REASON_LABELS[row.reason]}</span>),
    },
    { key: 'to', header: 'Para', cell: (row) => <b className="font-semibold">{planName(row.toPlanKey)}</b> },
    { key: 'cycle', header: 'Ciclo', cell: (row) => CYCLE_LABELS[row.billingCycle] ?? row.billingCycle },
    {
      key: 'by',
      header: 'Por',
      cell: (row) => row.changedBy ?? <span className="text-ink-3">{row.reason === 'migration' ? 'Sistema' : '—'}</span>,
    },
  ]

  const currentPlanInfo = plans?.find((p) => p.key === plan.planKey)

  return (
    <div className="flex flex-col gap-5">
      <Card aria-labelledby="plano-atual-titulo">
        <CardHeader
          titleId="plano-atual-titulo"
          icon="card"
          title="Plano atual"
          subtitle="Nesta fase não há cobrança: a renovação é só informativa."
          actions={
            plan.planActive ? (
              <StatusBadge tone="ok" label="Ativo" />
            ) : (
              <StatusBadge tone="warn" label="Plano retirado" />
            )
          }
        />
        <div className="grid grid-cols-1 items-start gap-5 md:grid-cols-[auto_minmax(0,1fr)]">
          <div className="flex min-w-[180px] flex-col gap-1 rounded-xl bg-[linear-gradient(135deg,var(--color-ava-600),var(--color-ava-900))] px-5 py-4 text-white shadow-ava">
            <span className="text-[11px] font-semibold tracking-[0.08em] text-white/70 uppercase">Plano</span>
            <span className="font-brand text-[26px] leading-tight font-semibold tracking-[-0.02em]">{plan.planName}</span>
            <span className="text-[12.5px] text-white/80">{CYCLE_LABELS[plan.billingCycle] ?? plan.billingCycle}</span>
          </div>
          <KeyValueList
            items={[
              { label: 'Início', value: formatDate(plan.startedAt), numeric: true },
              { label: 'Renovação', value: `Renova em ${formatDate(plan.renewsAt)}` },
              ...(currentPlanInfo ? [{ label: 'Tokens do mês', value: formatPlanTokens(currentPlanInfo.monthlyTokens) }] : []),
            ]}
          />
        </div>
        {!plan.planActive && (
          <Alert tone="warn" className="mt-4">
            Este plano foi retirado do catálogo. O agente continua com as regras dele, mas ao trocar não será possível voltar
            para ele.
          </Alert>
        )}
      </Card>

      <Card aria-labelledby="plano-trocar-titulo">
        <CardHeader
          titleId="plano-trocar-titulo"
          icon="refresh"
          title="Trocar plano"
          subtitle={
            plan.canChange
              ? 'Escolha outro plano ou ciclo. Recursos que saírem do plano são desligados, e as configurações ficam guardadas.'
              : 'Compare os planos disponíveis.'
          }
        />
        <div className="flex flex-col gap-3.5">
          {!plan.canChange && (
            <Alert tone="info" icon="lock">
              Só o dono do agente pode trocar o plano.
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
            <PlanCards
              plans={catalog.plans}
              cycle={viewCycle}
              onCycleChange={setCycle}
              selectedKey={viewCycle === plan.billingCycle ? plan.planKey : null}
              currentKey={plan.planKey}
              onSelect={handleSelect}
              busyKey={busyKey}
              disabled={!plan.canChange}
              label="Planos disponíveis"
            />
          )}
        </div>
      </Card>

      <Card aria-labelledby="plano-historico-titulo">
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
