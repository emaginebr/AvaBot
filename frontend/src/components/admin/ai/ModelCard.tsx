import type {
  AgentAiConfigInfo,
  AiApiFormat,
  AiCatalogInfo,
  AiConnectionTestResult,
  AiMode,
  AiProvider,
} from '../../../types/aiConfig'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import { Card, CardHeader } from '../ui/Card'
import Field from '../ui/Field'
import { Input, Select } from '../ui/Input'
import PasswordInput from '../ui/PasswordInput'
import RadioCardGroup from '../ui/RadioCardGroup'
import StatusBadge from '../ui/StatusBadge'

export interface ModelFormState {
  mode: AiMode
  provider: AiProvider
  model: string
  apiFormat: AiApiFormat
  baseUrl: string
  apiKey: string
  removeApiKey: boolean
}

export type ModelFieldErrors = Partial<Record<'provider' | 'model' | 'apiFormat' | 'baseUrl' | 'apiKey', string>>

interface ModelCardProps {
  catalog: AiCatalogInfo
  config: AgentAiConfigInfo
  form: ModelFormState
  errors: ModelFieldErrors
  testing: boolean
  testResult: AiConnectionTestResult | null
  onChange: (patch: Partial<ModelFormState>) => void
  onTest: () => void
}

/** Cartão "Modelo" (feature 027, contracts/ui.md): AvaBot ou próprios, provedor, modelo, URL e chave. */
const ModelCard = ({ catalog, config, form, errors, testing, testResult, onChange, onTest }: ModelCardProps) => {
  const providerInfo = catalog.providers.find((p) => p.provider === form.provider)
  const models = providerInfo?.models ?? []
  const isCurrentOutsideList =
    form.model !== '' && !models.includes(form.model) && config.provider === form.provider && config.model === form.model

  // A chave salva só vale para o provedor em que foi salva.
  const sameProviderAsSaved = config.provider === form.provider
  const hasSavedKey = config.hasApiKey && sameProviderAsSaved
  const keySaved = hasSavedKey && !form.removeApiKey
  const providerChangedWithSavedKey = config.hasApiKey && config.provider !== null && !sameProviderAsSaved

  const changeProvider = (provider: AiProvider) => {
    const info = catalog.providers.find((p) => p.provider === provider)
    const model = config.provider === provider && config.model ? config.model : (info?.models[0] ?? '')
    onChange({ provider, model, apiKey: '', removeApiKey: false, baseUrl: provider === 'qwen' ? form.baseUrl : '' })
  }

  const changeFormat = (apiFormat: AiApiFormat) => {
    const defaults = providerInfo?.defaultUrls ?? {}
    const previousDefault = defaults[form.apiFormat] ?? ''
    // A URL padrão acompanha o tipo; uma URL própria digitada fica.
    const baseUrl = form.baseUrl === '' || form.baseUrl === previousDefault ? (defaults[apiFormat] ?? '') : form.baseUrl
    onChange({ apiFormat, baseUrl })
  }

  const keyHint = form.removeApiKey ? (
    <span className="text-err">A chave salva será removida ao salvar.</span>
  ) : providerChangedWithSavedKey ? (
    <span className="text-warn">A chave salva do provedor anterior será removida ao salvar.</span>
  ) : hasSavedKey ? (
    'Uma chave está salva e não é exibida aqui. Deixe o campo em branco para mantê-la.'
  ) : (
    'A chave é guardada cifrada e nunca é exibida.'
  )

  return (
    <Card aria-labelledby="ia-modelo-titulo">
      <CardHeader
        titleId="ia-modelo-titulo"
        icon="spark"
        title="Modelo"
        subtitle="De onde vem o modelo que gera as respostas do agente."
      />
      <div className="flex flex-col gap-4">
        <RadioCardGroup<AiMode>
          name="ai-mode"
          legend="Origem do modelo"
          hideLegend
          value={form.mode}
          onChange={(mode) => onChange({ mode })}
          options={[
            {
              value: 'avabot',
              title: 'Modelos da AvaBot',
              description: 'Sem chave: incluídos na cota mensal de tokens do agente.',
            },
            {
              value: 'own',
              title: 'Modelos próprios',
              description: 'Use a sua chave da OpenAI, do Qwen ou do Claude. Sem cota da AvaBot.',
            },
          ]}
        />

        {form.mode === 'avabot' ? (
          catalog.avabot.configured ? (
            <Alert tone="info" icon="spark">
              Usando <b>{catalog.avabot.providerLabel}</b> · <b>{catalog.avabot.model}</b>, fornecidos pela AvaBot.
              Incluídos na cota mensal de tokens.
            </Alert>
          ) : (
            <Alert tone="warn">
              Os modelos da AvaBot não estão configurados neste ambiente. O agente responde "Sistema não disponível"
              até a configuração, ou use modelos próprios.
            </Alert>
          )
        ) : (
          <div className="flex flex-col gap-4">
            <RadioCardGroup<AiProvider>
              name="ai-provider"
              legend="Provedor"
              value={form.provider}
              onChange={changeProvider}
              options={catalog.providers.map((p) => ({ value: p.provider, title: p.label }))}
            />
            {errors.provider && <p className="m-0 text-[12.5px] text-err">{errors.provider}</p>}

            <div className="grid grid-cols-1 gap-x-[18px] gap-y-4 md:grid-cols-2">
              <Field id="ai-model" label="Modelo" required error={errors.model}>
                <Select value={form.model} onChange={(e) => onChange({ model: e.target.value })}>
                  {isCurrentOutsideList && <option value={form.model}>{form.model} (atual)</option>}
                  {models.map((model) => (
                    <option key={model} value={model}>
                      {model}
                    </option>
                  ))}
                </Select>
              </Field>

              {providerInfo?.requiresApiFormat && (
                <RadioCardGroup<AiApiFormat>
                  name="ai-format"
                  legend="Tipo de URL"
                  value={form.apiFormat}
                  onChange={changeFormat}
                  options={[
                    { value: 'openai', title: 'Compatível com OpenAI' },
                    { value: 'anthropic', title: 'Compatível com Claude' },
                  ]}
                />
              )}

              {providerInfo?.requiresApiFormat && (
                <Field
                  id="ai-base-url"
                  label="URL"
                  hint="Já vem com a URL padrão do tipo escolhido."
                  error={errors.baseUrl ?? errors.apiFormat}
                  className="md:col-span-2"
                >
                  <Input
                    type="url"
                    mono
                    value={form.baseUrl}
                    onChange={(e) => onChange({ baseUrl: e.target.value })}
                    placeholder={providerInfo.defaultUrls?.[form.apiFormat] ?? 'https://'}
                    spellCheck={false}
                  />
                </Field>
              )}

              <Field
                id="ai-api-key"
                label="Chave de API"
                required={!hasSavedKey}
                labelAside={keySaved ? <StatusBadge tone="ok" icon="lock" label="Chave salva" /> : undefined}
                hint={keyHint}
                error={errors.apiKey}
                className="md:col-span-2"
                footer={
                  hasSavedKey ? (
                    <div className="mt-1">
                      <Button
                        size="sm"
                        variant={form.removeApiKey ? 'secondary' : 'dangerGhost'}
                        aria-pressed={form.removeApiKey}
                        onClick={() => onChange({ removeApiKey: !form.removeApiKey })}
                      >
                        {form.removeApiKey ? 'Cancelar remoção' : 'Remover chave salva'}
                      </Button>
                    </div>
                  ) : undefined
                }
              >
                <PasswordInput
                  mono
                  value={form.apiKey}
                  onChange={(e) => onChange({ apiKey: e.target.value })}
                  autoComplete="new-password"
                  spellCheck={false}
                  revealable={form.apiKey !== ''}
                  placeholder={keySaved ? '••••••••••••' : 'Cole a chave do provedor'}
                />
              </Field>
            </div>
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3">
          <Button size="sm" icon="plug" onClick={onTest} loading={testing}>
            {testing ? 'Testando...' : 'Testar conexão'}
          </Button>
          <div aria-live="polite" className="min-w-0 flex-1 text-[13px]">
            {testResult && (
              <span className={testResult.success ? 'text-ok' : 'text-err'}>{testResult.message}</span>
            )}
          </div>
        </div>
      </div>
    </Card>
  )
}

export default ModelCard
