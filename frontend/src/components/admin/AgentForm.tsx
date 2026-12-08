import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo, AgentInsertInfo } from '../../types/agent'
import type { BillingCycle } from '../../types/plan'
import { DEFAULT_AGENT_NAME, FREE_PLAN_KEY } from '../../types/plan'
import AgentImageField from './AgentImageField'
import CycleToggle from './plans/CycleToggle'
import PlanPicker from './plans/PlanPicker'
import { agentHasFeature, annualDiscountOf } from './plans/planFormat'
import Alert from './ui/Alert'
import Button, { ButtonLink } from './ui/Button'
import { Card, CardFooter, CardHeader } from './ui/Card'
import Checkbox from './ui/Checkbox'
import Field from './ui/Field'
import { Input, Textarea } from './ui/Input'
import { ErrorState, LoadingState } from './ui/States'

interface AgentFormProps {
  initialData?: AgentInsertInfo
  /** Agente em edição (imagem e plano atual). */
  agent?: AgentInfo | null
  onSubmit: (data: AgentInsertInfo) => Promise<void>
  loading: boolean
  isEditing?: boolean
}

const EMPTY_AGENT: AgentInsertInfo = {
  name: '',
  description: null,
  collectName: false,
  collectEmail: false,
  collectPhone: false,
  telegramBotName: null,
  telegramBotToken: null,
  planKey: null,
  billingCycle: 'monthly',
}

const PLAN_REQUIRED = 'Escolha um plano.'
const PLAN_ERROR_ID = 'agente-plano-erro'

/**
 * Formulário de criação/edição. Os dados iniciais valem na montagem: a página remonta o
 * formulário (key) quando o agente termina de carregar, em vez de copiar a prop num effect.
 * Prompt e modelo ficam na página "Modelos de IA" (feature 027); o plano só aparece na criação
 * (feature 028) — na edição, a troca fica na página "Plano".
 */
const AgentForm = ({ initialData, agent = null, onSubmit, loading, isEditing = false }: AgentFormProps) => {
  const [formData, setFormData] = useState<AgentInsertInfo>(() => initialData ?? EMPTY_AGENT)
  const [planError, setPlanError] = useState<string | null>(null)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogLoading = usePlanStore((state) => state.loading)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)

  useEffect(() => {
    if (!isEditing) loadCatalog()
  }, [isEditing, loadCatalog])

  const isFree = !isEditing && formData.planKey === FREE_PLAN_KEY
  // Na edição, sem personalização no plano o servidor recusa mudar o nome (403).
  const nameLocked = isEditing && agent != null && !agentHasFeature(agent, 'customBranding')
  const nameHint = isFree
    ? `No plano Gratuito o agente se chama ${DEFAULT_AGENT_NAME}.`
    : nameLocked
      ? agent?.planKey === FREE_PLAN_KEY
        ? 'O plano Gratuito não permite alterar o nome nem a imagem do agente.'
        : `O plano ${agent?.planName ?? ''} não permite alterar o nome do agente.`
      : undefined

  const handleChange = (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => {
    const { name, value, type } = e.target
    if (type === 'checkbox') {
      setFormData((prev) => ({ ...prev, [name]: (e.target as HTMLInputElement).checked }))
    } else {
      setFormData((prev) => ({ ...prev, [name]: value || null }))
    }
  }

  const handleSelectPlan = (planKey: string) => {
    setFormData((prev) => ({ ...prev, planKey }))
    setPlanError(null)
  }

  const handleCycleChange = (billingCycle: BillingCycle) => setFormData((prev) => ({ ...prev, billingCycle }))

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!isEditing && !formData.planKey) {
      setPlanError(PLAN_REQUIRED)
      document.getElementById('agente-plano-titulo')?.scrollIntoView({ behavior: 'smooth', block: 'start' })
      return
    }
    // No Gratuito o agente nasce "Ava" (o servidor ignora o nome; mandamos o mesmo valor).
    await onSubmit(isFree ? { ...formData, name: DEFAULT_AGENT_NAME } : formData)
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-5" noValidate={!isEditing && !formData.planKey}>
      {!isEditing && (
        <Card aria-labelledby="agente-plano-titulo">
          <CardHeader
            titleId="agente-plano-titulo"
            icon="card"
            title="Plano"
            subtitle="Escolha o que o agente pode usar. Dá para trocar depois na página Plano."
            actions={
              catalog ? (
                <CycleToggle
                  cycle={formData.billingCycle ?? 'monthly'}
                  onChange={handleCycleChange}
                  discount={annualDiscountOf(catalog.plans)}
                />
              ) : undefined
            }
          />
          <div className="flex flex-col gap-3.5">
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
                cycle={formData.billingCycle ?? 'monthly'}
                mode="select"
                selectedKey={formData.planKey}
                onChoose={handleSelectPlan}
                label="Escolha o plano do agente"
                describedBy={planError ? PLAN_ERROR_ID : undefined}
                invalid={Boolean(planError)}
              />
            )}
            {planError && (
              <p id={PLAN_ERROR_ID} role="alert" className="m-0 text-[12.5px] font-medium text-err">
                {planError}
              </p>
            )}
            <Alert tone="info" icon="info">
              O agente começa no Gratuito. Num plano pago, depois de salvar você segue para o pagamento da assinatura, e o
              plano vale assim que o pagamento for confirmado.
            </Alert>
          </div>
        </Card>
      )}

      <Card aria-labelledby="agente-identidade-titulo">
        <CardHeader
          titleId="agente-identidade-titulo"
          icon="bot"
          title="Identidade"
          subtitle="Como o agente se apresenta no painel e no chat."
        />
        <div className="grid grid-cols-1 gap-x-[18px] gap-y-4 md:grid-cols-2">
          <Field
            id="name"
            label="Nome do agente"
            required={!isFree && !nameLocked}
            hint={nameHint}
          >
            <Input
              type="text"
              name="name"
              value={isFree ? DEFAULT_AGENT_NAME : formData.name}
              onChange={handleChange}
              required={!isFree && !nameLocked}
              disabled={isFree || nameLocked}
              placeholder="Ex.: Bia, Assistente de Vendas"
            />
          </Field>

          <Field id="description" label="Descrição" tag="opcional">
            <Textarea
              name="description"
              value={formData.description ?? ''}
              onChange={handleChange}
              rows={2}
              placeholder="Breve descrição do agente"
            />
          </Field>
        </div>
        {isEditing && agent && <AgentImageField agent={agent} />}
      </Card>

      {isEditing && (
        <Alert tone="info" icon="spark">
          Prompt e modelo ficam em{' '}
          <Link to="/admin/ai-models" className="font-medium underline">
            Modelos de IA
          </Link>
          .
        </Alert>
      )}

      {isEditing && (
        <Alert tone="info" icon="card">
          {agent?.planName ? (
            <>
              Plano atual: <b className="font-semibold">{agent.planName}</b>.{' '}
            </>
          ) : null}
          Para trocar o plano, use a página{' '}
          <Link to="/admin/plan" className="font-medium underline">
            Plano
          </Link>{' '}
          com este agente selecionado.
        </Alert>
      )}

      <Card aria-labelledby="agente-coleta-titulo">
        <CardHeader
          titleId="agente-coleta-titulo"
          icon="user"
          title="Coleta de dados do visitante"
          subtitle="Selecione quais informações o agente deve solicitar antes de iniciar a conversa."
        />
        <fieldset className="m-0 min-w-0 border-0 p-0">
          <legend className="sr-only">Dados solicitados ao visitante</legend>
          <div className="flex flex-wrap gap-2.5">
            <Checkbox name="collectName" checked={formData.collectName} onChange={handleChange} label="Solicitar nome" />
            <Checkbox name="collectEmail" checked={formData.collectEmail} onChange={handleChange} label="Solicitar e-mail" />
            <Checkbox name="collectPhone" checked={formData.collectPhone} onChange={handleChange} label="Solicitar telefone" />
          </div>
        </fieldset>
        <CardFooter
          note={
            <>
              Campos com <span className="text-err">*</span> são obrigatórios.
            </>
          }
        >
          <ButtonLink to="/admin/agents">Cancelar</ButtonLink>
          <Button type="submit" variant="primary" loading={loading}>
            {loading ? 'Salvando...' : 'Salvar'}
          </Button>
        </CardFooter>
      </Card>
    </form>
  )
}

export default AgentForm
