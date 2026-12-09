import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import AdminIcon from '../../components/admin/AdminIcon'
import FocusLayout from '../../components/admin/onboarding/FocusLayout'
import WizardActionBar from '../../components/admin/onboarding/WizardActionBar'
import { checkoutUrl } from '../../components/admin/payments/checkout/checkoutParams'
import CycleToggle from '../../components/admin/plans/CycleToggle'
import { annualDiscountOf, CYCLE_LABELS, formatMoney } from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import Button from '../../components/admin/ui/Button'
import CharCounter from '../../components/admin/ui/CharCounter'
import Field from '../../components/admin/ui/Field'
import { Textarea } from '../../components/admin/ui/Input'
import { ErrorState, LoadingState } from '../../components/admin/ui/States'
import { cx } from '../../components/admin/ui/cx'
import PlanCards from '../../components/plans/PlanCards'
import type { PlanCardsStatus } from '../../components/plans/PlanCards'
import { clearFirstAgentWizard, readFirstAgentWizard, saveFirstAgentWizard } from '../../lib/firstAgentWizard'
import { clearSignupPlan, readSignupPlan } from '../../lib/signupPlan'
import { AgentImageService } from '../../Services/AgentImageService'
import { AgentService } from '../../Services/AgentService'
import { useAgentStore } from '../../stores/useAgentStore'
import { minimumPlanFor, usePlanStore } from '../../stores/usePlanStore'
import type { AgentImagePreset, AgentInfo } from '../../types/agent'
import type { BillingCycle } from '../../types/plan'
import { FREE_PLAN_KEY } from '../../types/plan'

const NAME_MAX = 260
const DESCRIPTION_MAX = 280
const STEP_PARAM = 'etapa'
const STEP_PLAN = 'plano'
const TITLE_ID = 'wizard-titulo'
const PAGE_BG = 'bg-[linear-gradient(180deg,var(--color-ava-50),#fff_280px)]'

const H1 = 'm-0 font-brand text-[28px] leading-[1.1] font-semibold tracking-[-0.025em] text-ink outline-none md:text-[32px]'

/**
 * Wizard "Crie seu agente" (feature 036, `/admin/comecar`): 1 Dados básicos · 2 Selecionar plano ·
 * 3 Pagamento (o checkout com `origem=primeiro-agente`). O id do agente criado na etapa 1 fica no
 * `sessionStorage` (`avabot.firstAgentWizard`): sem ele, uma conta que já tem agentes volta a `/admin`.
 */
const FirstAgentWizardPage = () => {
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()

  const agents = useAgentStore((state) => state.agents)
  const agentsError = useAgentStore((state) => state.error)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const selectAgent = useAgentStore((state) => state.selectAgent)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)

  const [agentsChecked, setAgentsChecked] = useState(false)
  const [marker, setMarker] = useState(() => readFirstAgentWizard())
  const [signupPlan] = useState(() => readSignupPlan())

  // Etapa 1
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [preset, setPreset] = useState<string | null>(null)
  const [presets, setPresets] = useState<AgentImagePreset[]>([])
  const [nameError, setNameError] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const [createError, setCreateError] = useState<string | null>(null)
  const [createErrorKey, setCreateErrorKey] = useState(0)

  // Etapa 2 (null = ainda não mexeu: vale o plano lembrado ou o Gratuito)
  const [chosenKey, setChosenKey] = useState<string | null>(null)
  const [chosenCycle, setChosenCycle] = useState<BillingCycle | null>(null)

  const titleRef = useRef<HTMLHeadingElement>(null)
  const nameRef = useRef<HTMLInputElement>(null)
  const createErrorRef = useRef<HTMLDivElement>(null)

  const reloadAgents = () => {
    setAgentsChecked(false)
    loadAgents().finally(() => setAgentsChecked(true))
  }

  useEffect(() => {
    let alive = true
    loadAgents().finally(() => {
      if (alive) setAgentsChecked(true)
    })
    loadCatalog()
    AgentImageService.listPresets()
      .then((result) => {
        if (alive && result.sucesso && result.dados) setPresets(result.dados)
      })
      .catch(() => {
        // Sem a galeria, fica só a imagem padrão.
      })
    return () => {
      alive = false
    }
  }, [loadAgents, loadCatalog])

  const agent: AgentInfo | null = marker ? agents.find((a) => a.agentId === marker.agentId) ?? null : null
  const step: 1 | 2 = agent && searchParams.get(STEP_PARAM) === STEP_PLAN ? 2 : 1

  // A cada troca de etapa, o foco vai ao título.
  useEffect(() => {
    if (agentsChecked) titleRef.current?.focus()
  }, [step, agentsChecked])

  useEffect(() => {
    if (createErrorKey > 0) createErrorRef.current?.focus()
  }, [createErrorKey])

  // ---------- Guardas ----------
  if (!agentsChecked) {
    return (
      <FocusLayout current={1} done={[]}>
        <main className={cx('flex-1 px-4 pt-8 pb-28 sm:px-6 md:pt-12', PAGE_BG)}>
          <div className="mx-auto max-w-[620px]">
            <LoadingState label="Carregando…" rows={3} />
          </div>
        </main>
      </FocusLayout>
    )
  }

  if (agentsError) {
    return (
      <FocusLayout current={1} done={[]}>
        <main className={cx('flex-1 px-4 pt-8 pb-28 sm:px-6 md:pt-12', PAGE_BG)}>
          <div className="mx-auto max-w-[620px]">
            <ErrorState description={agentsError} onRetry={reloadAgents} />
          </div>
        </main>
      </FocusLayout>
    )
  }

  // Conta com agentes fora do próprio fluxo (sem marcador, ou marcador de um agente que não existe mais).
  if (agents.length > 0 && !agent) {
    return <Navigate to="/admin" replace />
  }

  const plans = catalog?.plans
  const brandingPlan = plans ? minimumPlanFor(plans, 'customBranding') : null
  const rememberedValid = signupPlan && plans?.some((plan) => plan.key === signupPlan.planKey) ? signupPlan : null
  const selectedKey = chosenKey ?? rememberedValid?.planKey ?? FREE_PLAN_KEY
  const cycle: BillingCycle = chosenCycle ?? rememberedValid?.billingCycle ?? 'monthly'
  const selectedPlan = plans?.find((plan) => plan.key === selectedKey) ?? null
  const isFreeSelected = !selectedPlan || selectedPlan.monthlyPrice <= 0
  const cardsStatus: PlanCardsStatus = catalog ? 'ready' : catalogError ? 'error' : 'loading'

  const goToStep = (next: 1 | 2) => {
    const params = new URLSearchParams(searchParams)
    if (next === 2) params.set(STEP_PARAM, STEP_PLAN)
    else params.delete(STEP_PARAM)
    setSearchParams(params)
  }

  // ---------- Etapa 1: criar o agente ----------
  const handleCreate = async (event?: FormEvent) => {
    event?.preventDefault()
    if (agent) {
      goToStep(2)
      return
    }
    if (creating) return
    const trimmed = name.trim()
    if (!trimmed) {
      setNameError('Informe o nome do agente.')
      nameRef.current?.focus()
      return
    }
    setNameError(null)
    setCreateError(null)
    setCreating(true)
    try {
      // A API exige um plano na criação. O 1º plano com "Nome e imagem" mantém o nome digitado; como
      // é pago, o agente nasce no Gratuito e a resposta só avisa que falta pagar (ignorado aqui: o
      // plano é escolhido na etapa 2).
      if (!usePlanStore.getState().catalog) await loadCatalog()
      const currentPlans = usePlanStore.getState().catalog?.plans ?? []
      const planKey = minimumPlanFor(currentPlans, 'customBranding')?.key ?? FREE_PLAN_KEY
      const result = await AgentService.create({
        name: trimmed,
        description: description.trim() || null,
        collectName: false,
        collectEmail: false,
        collectPhone: false,
        telegramBotName: null,
        telegramBotToken: null,
        planKey,
        billingCycle: 'monthly',
      })
      if (!result.sucesso || !result.dados) {
        setCreateError(result.mensagem || '')
        setCreateErrorKey((k) => k + 1)
        return
      }
      const created = result.dados
      let pendingPreset: string | null = preset
      if (preset) {
        // No Gratuito a API recusa (o recurso é do Basic em diante): a escolha fica guardada e é
        // gravada quando o plano pago for confirmado no checkout do wizard.
        try {
          const presetResult = await AgentImageService.selectPreset(created.agentId, preset)
          if (presetResult.sucesso) pendingPreset = null
        } catch {
          // Segue com a imagem pendente.
        }
      }
      const nextMarker = { agentId: created.agentId, pendingPreset }
      saveFirstAgentWizard(nextMarker)
      setMarker(nextMarker)
      await loadAgents()
      selectAgent(useAgentStore.getState().agents.find((a) => a.agentId === created.agentId) ?? created)
      goToStep(2)
    } catch {
      setCreateError('Erro ao conectar com o servidor.')
      setCreateErrorKey((k) => k + 1)
    } finally {
      setCreating(false)
    }
  }

  // ---------- Etapa 2: plano ----------
  const handleFinishFree = () => {
    const agentName = agent?.name ?? ''
    clearSignupPlan()
    clearFirstAgentWizard()
    toast.success(`Agente ${agentName} criado!`)
    navigate('/admin', { replace: true })
  }

  const handleGoToPayment = () => {
    if (!agent || !selectedPlan) return
    navigate(
      checkoutUrl({ tipo: 'assinatura', agente: agent.agentId, plano: selectedPlan.key, ciclo: cycle, origem: 'primeiro-agente' }),
    )
  }

  if (step === 2 && agent) {
    return (
      <FocusLayout current={2} done={[1]} paymentSkipped={!!catalog && isFreeSelected}>
        <main className={cx('flex-1 px-4 pt-8 pb-8 sm:px-6 md:pt-10', PAGE_BG)}>
          <div className="mx-auto max-w-6xl">
            <div className="mb-4 flex flex-wrap items-end justify-between gap-x-6 gap-y-3">
              <div>
                <h1 id={TITLE_ID} ref={titleRef} tabIndex={-1} className={H1}>
                  Escolha o plano
                </h1>
                <p className="mt-1.5 mb-0 text-[14.5px] text-ink-2">
                  Para o agente <b className="font-semibold break-words text-ink">{agent.name}</b>. Você pode trocar de plano quando
                  quiser.
                </p>
              </div>
              {plans && plans.length > 0 && (
                <CycleToggle cycle={cycle} onChange={setChosenCycle} discount={annualDiscountOf(plans)} discountLabel="long" />
              )}
            </div>
            <PlanCards
              plans={plans}
              status={cardsStatus}
              onRetry={() => loadCatalog(true)}
              cycle={cycle}
              mode="select"
              selectedKey={selectedKey}
              onSelect={setChosenKey}
              rememberedKey={rememberedValid?.planKey ?? null}
              labelledBy={TITLE_ID}
              idPrefix="w"
            />
          </div>
        </main>
        <WizardActionBar
          width="wide"
          summary={
            !selectedPlan ? (
              ''
            ) : isFreeSelected ? (
              <>
                <b className="font-semibold text-ink">{selectedPlan.name}</b> · sem pagamento
              </>
            ) : (
              <>
                <b className="font-semibold text-ink">{selectedPlan.name}</b> · {CYCLE_LABELS[cycle].toLowerCase()} ·{' '}
                <span className="font-ui-mono text-ink">
                  {formatMoney(cycle === 'annual' ? selectedPlan.annualMonthlyPrice : selectedPlan.monthlyPrice)}
                </span>
                /mês
              </>
            )
          }
        >
          <Button icon="back" onClick={() => goToStep(1)} className="min-h-11">
            Voltar
          </Button>
          {isFreeSelected ? (
            <Button variant="primary" icon="check" onClick={handleFinishFree} disabled={!catalog} className="min-h-11 max-sm:flex-1">
              Concluir
            </Button>
          ) : (
            <Button variant="primary" icon="card" onClick={handleGoToPayment} disabled={!catalog} className="min-h-11 max-sm:flex-1">
              Ir para o pagamento
            </Button>
          )}
        </WizardActionBar>
      </FocusLayout>
    )
  }

  // ---------- Etapa 1 ----------
  const brandingPlanName = brandingPlan?.name ?? 'Basic'

  return (
    <FocusLayout current={1} done={[]}>
      <main className={cx('flex-1 px-4 pt-8 pb-28 sm:px-6 md:pt-12', PAGE_BG)}>
        <form id="wizard-dados" className="mx-auto max-w-[620px]" noValidate aria-labelledby={TITLE_ID} onSubmit={handleCreate}>
          <h1 id={TITLE_ID} ref={titleRef} tabIndex={-1} className={H1}>
            Crie seu agente
          </h1>

          {agent ? (
            <>
              <Alert tone="ok" className="mt-5 text-[13.5px]">
                Agente criado no Gratuito. Nome e descrição você edita depois, no painel.
              </Alert>
              <dl className="m-0 mt-4 grid gap-4 rounded-2xl border border-gray-200 bg-white p-5 shadow-card md:p-6">
                <div className="flex items-center gap-3">
                  <img src={AgentImageService.resolveUrl(agent.imageUrl)} alt="" className="h-12 w-12 rounded-full object-cover" />
                  <div className="min-w-0">
                    <dt className="text-[12px] font-medium tracking-wide text-ink-3 uppercase">Nome do agente</dt>
                    <dd className="m-0 font-brand text-[17px] font-semibold break-words text-ink">{agent.name}</dd>
                  </div>
                </div>
                {agent.description && (
                  <div>
                    <dt className="text-[12px] font-medium tracking-wide text-ink-3 uppercase">Descrição</dt>
                    <dd className="m-0 mt-0.5 text-[14px] break-words text-ink-2">{agent.description}</dd>
                  </div>
                )}
                <p className="m-0 flex items-center gap-1.5 border-t border-gray-100 pt-3 text-[12.5px] text-ink-3">
                  <AdminIcon name="lock" className="h-3.5 w-3.5" />
                  Editar depois no painel
                </p>
              </dl>
            </>
          ) : (
            <>
              <p className="mt-2 mb-0 text-[14.5px] text-ink-2">
                Comece pelo básico. Instruções, base de conhecimento e canais você configura depois, no painel.
              </p>

              {createError !== null && (
                <div ref={createErrorRef} tabIndex={-1} className="mt-5 outline-none">
                  <Alert
                    key={createErrorKey}
                    tone="err"
                    live
                    className="text-[13.5px]"
                    action={
                      <Button size="sm" onClick={() => void handleCreate()} disabled={creating}>
                        Tentar de novo
                      </Button>
                    }
                  >
                    Não foi possível criar o agente.{createError ? ` ${createError}` : ''}
                  </Alert>
                </div>
              )}

              <div className="mt-6 flex flex-col gap-5 rounded-2xl border border-gray-200 bg-white p-5 shadow-card md:p-6">
                <Field id="wizard-nome" label="Nome do agente" required error={nameError ?? undefined}>
                  <input
                    ref={nameRef}
                    id="wizard-nome"
                    name="name"
                    type="text"
                    required
                    autoFocus
                    autoComplete="off"
                    maxLength={NAME_MAX}
                    placeholder="Ex.: Ava Atendimento"
                    aria-invalid={nameError ? true : undefined}
                    aria-describedby={nameError ? 'wizard-nome-err' : undefined}
                    value={name}
                    onChange={(event) => {
                      setName(event.target.value)
                      if (nameError && event.target.value.trim()) setNameError(null)
                    }}
                    className={cx(
                      'h-11 w-full rounded-xl border bg-white px-3.5 text-[14px] text-ink outline-none placeholder:text-ink-3 focus:border-ava-600 focus:ring-4 focus:ring-ava-100',
                      nameError ? 'border-err' : 'border-gray-300',
                    )}
                  />
                </Field>

                <Field
                  id="wizard-descricao"
                  label="Descrição"
                  tag="opcional"
                  hint="Uma frase sobre o que o agente faz."
                  footer={<CharCounter value={description.length} max={DESCRIPTION_MAX} />}
                >
                  <Textarea
                    name="description"
                    rows={2}
                    maxLength={DESCRIPTION_MAX}
                    placeholder="Ex.: Atende os clientes da loja e tira dúvidas sobre pedidos."
                    value={description}
                    onChange={(event) => setDescription(event.target.value)}
                    className="resize-none"
                  />
                </Field>

                <fieldset className="m-0 min-w-0 border-0 p-0">
                  <legend className="mb-2 flex items-center gap-1.5 p-0 text-[13px] font-medium text-ink">
                    Imagem <span className="text-xs font-normal text-ink-3">opcional</span>
                  </legend>
                  <div className="flex flex-wrap gap-2.5" role="radiogroup" aria-label="Imagem do agente" aria-describedby="wizard-imagem-dica">
                    <PresetTile name="Padrão" src={AgentImageService.resolveUrl(null)} checked={preset === null} onSelect={() => setPreset(null)} />
                    {presets.map((item) => (
                      <PresetTile
                        key={item.key}
                        name={item.name}
                        src={AgentImageService.resolveUrl(item.imageUrl)}
                        checked={preset === item.key}
                        onSelect={() => setPreset(item.key)}
                      />
                    ))}
                  </div>
                  <p id="wizard-imagem-dica" className="mt-2 mb-0 flex items-start gap-1.5 text-[12.5px] text-ink-3">
                    <AdminIcon name="info" className="mt-0.5 h-3.5 w-3.5 flex-none" />
                    A imagem escolhida aparece a partir do plano {brandingPlanName}. No Gratuito, o agente usa a imagem padrão.
                  </p>
                </fieldset>
              </div>
            </>
          )}
        </form>
      </main>
      <WizardActionBar>
        <Button
          variant="primary"
          type="submit"
          form="wizard-dados"
          loading={creating}
          className="min-h-11 px-5 max-sm:w-full"
        >
          {creating ? 'Criando agente…' : 'Continuar'}
          {!creating && <AdminIcon name="arrow" className="h-4 w-4" />}
        </Button>
      </WizardActionBar>
    </FocusLayout>
  )
}

interface PresetTileProps {
  name: string
  src: string
  checked: boolean
  onSelect: () => void
}

/** Quadro de 88 px de uma imagem pronta (radio nativo escondido, foco visível no quadro). */
const PresetTile = ({ name, src, checked, onSelect }: PresetTileProps) => (
  <label className="flex w-[88px] cursor-pointer flex-col items-center gap-1.5 rounded-xl border border-gray-200 p-2 text-center text-[12.5px] text-ink-2 has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:font-medium has-checked:text-ava-800 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600">
    <input type="radio" name="wizard-imagem" checked={checked} onChange={onSelect} className="sr-only" />
    <img src={src} alt="" className="h-14 w-14 rounded-full object-cover" />
    <span className="w-full truncate">{name}</span>
  </label>
)

export default FirstAgentWizardPage
