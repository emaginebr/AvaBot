import { useState } from 'react'
import { toast } from 'sonner'
import QuotaCard from '../../components/admin/ai/QuotaCard'
import { monthlyOf } from '../../components/admin/ai/quotaFormat'
import TokenPacksCard from '../../components/admin/plans/TokenPacksCard'
import Alert from '../../components/admin/ui/Alert'
import ModelCard from '../../components/admin/ai/ModelCard'
import type { ModelFieldErrors, ModelFormState } from '../../components/admin/ai/ModelCard'
import Button from '../../components/admin/ui/Button'
import { Card, CardFooter, CardHeader } from '../../components/admin/ui/Card'
import CharCounter from '../../components/admin/ui/CharCounter'
import Field from '../../components/admin/ui/Field'
import { Textarea } from '../../components/admin/ui/Input'
import PageHeader from '../../components/admin/ui/PageHeader'
import { ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAiConfig } from '../../hooks/useAiConfig'
import { useAgentStore } from '../../stores/useAgentStore'
import type {
  AgentAiConfigInfo,
  AgentAiConfigUpdateInfo,
  AiCatalogInfo,
  AiConnectionTestResult,
} from '../../types/aiConfig'
import { SYSTEM_PROMPT_MAX_LENGTH } from '../../types/aiConfig'

const TITLE = 'Modelos de IA'
const DESCRIPTION = 'Prompt de sistema e modelo que o agente usa para responder.'

const initialModelForm = (catalog: AiCatalogInfo, config: AgentAiConfigInfo): ModelFormState => {
  const provider = config.provider ?? catalog.providers[0]?.provider ?? 'openai'
  const info = catalog.providers.find((p) => p.provider === provider)
  const apiFormat = config.apiFormat ?? 'openai'
  return {
    mode: config.mode,
    provider,
    model: config.model ?? info?.models[0] ?? '',
    apiFormat,
    baseUrl: config.baseUrl ?? (provider === 'qwen' ? (info?.defaultUrls?.[apiFormat] ?? '') : ''),
    apiKey: '',
    removeApiKey: false,
  }
}

/** Erros que o backend devolve, encaixados no campo correspondente (contracts/api.md). */
const mapErrors = (messages: string[]): { fields: ModelFieldErrors; prompt?: string; other: string[] } => {
  const fields: ModelFieldErrors = {}
  let prompt: string | undefined
  const other: string[] = []
  for (const message of messages) {
    if (message.startsWith('Informe o prompt')) prompt = message
    else if (message === 'Escolha o provedor.') fields.provider = message
    else if (message === 'Escolha um modelo da lista.') fields.model = message
    else if (message === 'Escolha o tipo de URL do Qwen.') fields.apiFormat = message
    else if (message === 'Informe uma URL https válida.') fields.baseUrl = message
    else if (message.startsWith('Informe a chave') || message.startsWith('A chave de API')) fields.apiKey = message
    else other.push(message)
  }
  return { fields, prompt, other }
}

interface EditorProps {
  catalog: AiCatalogInfo
  config: AgentAiConfigInfo
  saving: boolean
  testing: boolean
  save: (info: AgentAiConfigUpdateInfo) => ReturnType<ReturnType<typeof useAiConfig>['save']>
  test: (info: AgentAiConfigUpdateInfo) => Promise<AiConnectionTestResult>
}

/** Formulário da página; remontado (key) quando o agente ou a configuração carregada muda. */
const AiModelsEditor = ({ catalog, config, saving, testing, save, test }: EditorProps) => {
  const [prompt, setPrompt] = useState(config.systemPrompt)
  const [form, setForm] = useState<ModelFormState>(() => initialModelForm(catalog, config))
  const [errors, setErrors] = useState<ModelFieldErrors>({})
  const [promptError, setPromptError] = useState<string>()
  const [testResult, setTestResult] = useState<AiConnectionTestResult | null>(null)
  // Saldo exibido. Tokens avulsos comprados no checkout (feature 032) entram na próxima leitura da
  // configuração, ao voltar para esta página.
  const quota = config.quota
  const [confirm, confirmDialog] = useConfirm()
  const noTokens = monthlyOf(quota).quota <= 0 && (quota.extraTokens ?? 0) <= 0

  const changeModel = (patch: Partial<ModelFormState>) => {
    setForm((prev) => ({ ...prev, ...patch }))
    setErrors({})
    setTestResult(null)
  }

  const payload = (): AgentAiConfigUpdateInfo =>
    form.mode === 'avabot'
      ? { mode: 'avabot', removeApiKey: false }
      : {
          mode: 'own',
          provider: form.provider,
          model: form.model,
          apiFormat: form.provider === 'qwen' ? form.apiFormat : null,
          baseUrl: form.provider === 'qwen' && form.baseUrl.trim() ? form.baseUrl.trim() : null,
          apiKey: form.apiKey.trim() || null,
          removeApiKey: form.removeApiKey,
        }

  const restoreDefault = async () => {
    const ok = await confirm({
      title: 'Restaurar o prompt padrão?',
      message: 'O texto atual do prompt será substituído pelo prompt padrão da AvaBot. A mudança só vale depois de salvar.',
      confirmLabel: 'Restaurar',
      tone: 'primary',
      icon: 'refresh',
    })
    if (ok) {
      setPrompt(catalog.defaultSystemPrompt)
      setPromptError(undefined)
    }
  }

  const handleTest = async () => {
    setTestResult(null)
    setTestResult(await test(payload()))
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!prompt.trim() || prompt.length > SYSTEM_PROMPT_MAX_LENGTH) {
      setPromptError('Informe o prompt de sistema (até 20.000 caracteres).')
      return
    }

    const result = await save({ ...payload(), systemPrompt: prompt })
    if (!result) return
    if (result.sucesso) {
      toast.success('Modelos de IA salvos')
      setErrors({})
      setPromptError(undefined)
      setForm((prev) => ({ ...prev, apiKey: '', removeApiKey: false }))
      return
    }

    const mapped = mapErrors(result.erros.length > 0 ? result.erros : [result.mensagem])
    setErrors(mapped.fields)
    setPromptError(mapped.prompt)
    if (mapped.other.length > 0) toast.error(mapped.other.join(' '))
    else if (!mapped.prompt && Object.keys(mapped.fields).length === 0) toast.error(result.mensagem)
  }

  return (
    <form onSubmit={handleSave} className="flex flex-col gap-5" noValidate>
      {config.mode === 'avabot' && (
        <>
          {noTokens && (
            <Alert tone="warn" icon="alert">
              Este plano não inclui tokens. Adicione tokens avulsos ou use modelos próprios.
            </Alert>
          )}
          <div className="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
            <QuotaCard quota={quota} />
            <TokenPacksCard agentId={config.agentId} />
          </div>
        </>
      )}

      <Card aria-labelledby="ia-prompt-titulo">
        <CardHeader
          titleId="ia-prompt-titulo"
          icon="bot"
          title="Prompt de sistema"
          subtitle="Instruções que definem o comportamento e a personalidade do agente."
          actions={
            <Button size="sm" icon="refresh" onClick={restoreDefault}>
              Restaurar padrão
            </Button>
          }
        />
        <Field
          id="ai-system-prompt"
          label="Prompt"
          required
          error={promptError}
          footer={
            <div className="mt-1 flex">
              <CharCounter value={prompt.length} max={SYSTEM_PROMPT_MAX_LENGTH} />
            </div>
          }
        >
          <Textarea
            value={prompt}
            onChange={(e) => {
              setPrompt(e.target.value)
              setPromptError(undefined)
            }}
            rows={12}
            mono
            maxLength={SYSTEM_PROMPT_MAX_LENGTH}
          />
        </Field>
      </Card>

      <ModelCard
        catalog={catalog}
        config={config}
        form={form}
        errors={errors}
        testing={testing}
        testResult={testResult}
        onChange={changeModel}
        onTest={handleTest}
      />

      <Card as="div">
        <CardFooter note="A chave de API nunca é exibida depois de salva.">
          <Button type="submit" variant="primary" loading={saving}>
            {saving ? 'Salvando...' : 'Salvar'}
          </Button>
        </CardFooter>
      </Card>

      {confirmDialog}
    </form>
  )
}

const AiModelsPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)
  const agentId = selectedAgent?.agentId ?? null
  const { catalog, config, loading, error, saving, testing, save, test, reload } = useAiConfig(agentId)

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={TITLE} description={DESCRIPTION} />
        <NoAgentState purpose="configurar os modelos de IA" />
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent.name} title={TITLE} description={DESCRIPTION} />
      {loading ? (
        <LoadingState rows={4} rowClassName="h-24" />
      ) : error || !catalog || !config ? (
        <ErrorState description={error ?? undefined} onRetry={reload} />
      ) : (
        <AiModelsEditor
          key={`${config.agentId}|${config.mode}|${config.provider}|${config.hasApiKey}`}
          catalog={catalog}
          config={config}
          saving={saving}
          testing={testing}
          save={save}
          test={test}
        />
      )}
    </div>
  )
}

export default AiModelsPage
