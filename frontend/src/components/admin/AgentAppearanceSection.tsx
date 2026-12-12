import { useRef, useState } from 'react'
import type { ChangeEvent } from 'react'
import { toast } from 'sonner'
import { AgentImageService } from '../../Services/AgentImageService'
import { AgentService } from '../../Services/AgentService'
import { useAgentStore } from '../../stores/useAgentStore'
import type { AgentInfo, AgentWidgetAvatarStyle, WidgetAvatarVariant } from '../../types/agent'
import {
  AVA_ON_PRIMARY,
  AVA_PRIMARY,
  DEFAULT_WIDGET_COLOR,
  isValidHex,
  normalizeHex,
  widgetCssVars,
} from '../../utils/widgetColor'
import AvatarBubble from '../chat/AvatarBubble'
import MessageBubble from '../chat/MessageBubble'
import AdminIcon from './AdminIcon'
import AgentImageField from './AgentImageField'
import { agentToInsertInfo } from './agentInsertInfo'
import Button from './ui/Button'
import { Card, CardFooter, CardHeader, CardSection } from './ui/Card'
import CharCounter from './ui/CharCounter'
import { cx } from './ui/cx'
import Field from './ui/Field'
import { Input } from './ui/Input'
import Switch from './ui/Switch'

const GREETING_MAX = 120
const DEFAULT_GREETING = 'Olá! Como posso ajudar?'
const COLOR_ERROR = 'Cor inválida. Use o formato #RRGGBB.'
const GREETING_ERROR = 'A mensagem do balão deve ter até 120 caracteres.'

/** Sugestões de cor (contracts/ui.md). */
const COLOR_SUGGESTIONS: { hex: string; name: string }[] = [
  { hex: DEFAULT_WIDGET_COLOR, name: 'Azul (padrão)' },
  { hex: '#16a34a', name: 'Verde' },
  { hex: '#0f766e', name: 'Verde-azulado' },
  { hex: '#7c3aed', name: 'Roxo' },
  { hex: '#9f1239', name: 'Vinho' },
  { hex: '#1f2937', name: 'Grafite' },
]

const STYLE_TO_VARIANT: Record<AgentWidgetAvatarStyle, WidgetAvatarVariant> = { 1: 'large', 2: 'small', 3: 'round' }

const STYLE_OPTIONS: { value: AgentWidgetAvatarStyle; title: string; description: string }[] = [
  { value: 1, title: 'Grande', description: 'Ilustração inteira, como hoje.' },
  { value: 2, title: 'Pequeno', description: 'A mesma ilustração, mais discreta.' },
  { value: 3, title: 'Redondo', description: 'Só o rosto, num círculo.' },
]

/** Miniatura de cada estilo: canto de uma página com o avatar no tamanho relativo. */
const StyleThumb = ({ style }: { style: AgentWidgetAvatarStyle }) => (
  <svg viewBox="0 0 64 44" aria-hidden="true" className="h-11 w-16 flex-none rounded-md bg-gray-50 ring-1 ring-gray-200">
    <rect x="6" y="7" width="30" height="3" rx="1.5" className="fill-gray-200" />
    <rect x="6" y="13" width="22" height="3" rx="1.5" className="fill-gray-200" />
    <rect x="6" y="19" width="26" height="3" rx="1.5" className="fill-gray-200" />
    {style === 1 && (
      <g style={{ fill: AVA_PRIMARY }}>
        <circle cx="51" cy="16" r="5" />
        <rect x="45" y="22" width="12" height="22" rx="5" />
      </g>
    )}
    {style === 2 && (
      <g style={{ fill: AVA_PRIMARY }}>
        <circle cx="53" cy="28" r="3.5" />
        <rect x="49" y="32.5" width="8" height="11.5" rx="3.5" />
      </g>
    )}
    {style === 3 && (
      <circle cx="53" cy="35" r="6" className="fill-white" style={{ stroke: AVA_PRIMARY }} strokeWidth="2" />
    )}
  </svg>
)

interface AgentAppearanceSectionProps {
  agent: AgentInfo
}

/**
 * Feature 039 (contracts/ui.md): código de instalação, aparência do widget (cor, estilo do avatar,
 * fechar, mensagem do balão e imagem) e prévia ao vivo. A página monta com `key={agentId}`.
 */
const AgentAppearanceSection = ({ agent }: AgentAppearanceSectionProps) => {
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const codeRef = useRef<HTMLTextAreaElement>(null)

  const [colorText, setColorText] = useState(() => agent.widgetColor ?? '')
  const [avatarStyle, setAvatarStyle] = useState<AgentWidgetAvatarStyle>(() => agent.widgetAvatarStyle ?? 1)
  const [allowClose, setAllowClose] = useState(() => agent.widgetAllowClose ?? false)
  const [greeting, setGreeting] = useState(() => agent.widgetGreeting ?? '')
  const [saving, setSaving] = useState(false)
  const [previewOpen, setPreviewOpen] = useState(false)

  // Mesma regra do formulário do agente: quem vê a página pode salvar (a API confere).
  const readOnly = saving

  const installCode = `<script src="${window.location.origin}/widget.js" data-agent="${agent.slug}" async></script>`

  const colorTrimmed = colorText.trim()
  const colorError = colorTrimmed !== '' && !isValidHex(colorTrimmed) ? COLOR_ERROR : null
  const greetingLength = greeting.trim().length
  const greetingError = greetingLength > GREETING_MAX ? GREETING_ERROR : null
  const previewColor = normalizeHex(colorTrimmed) ?? DEFAULT_WIDGET_COLOR
  const previewGreeting = greeting.trim() || DEFAULT_GREETING
  const displayName = agent.displayName || agent.name
  const avatarSrc = AgentImageService.resolveUrl(agent.imageUrl)

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(installCode)
      toast.success('Código copiado')
    } catch {
      codeRef.current?.focus()
      codeRef.current?.select()
      toast.info('Selecione e copie o código')
    }
  }

  const handlePicker = (event: ChangeEvent<HTMLInputElement>) => setColorText(event.target.value.toLowerCase())

  const handleSave = async () => {
    if (colorError || greetingError) {
      toast.error(colorError ?? greetingError ?? 'Confira os campos da aparência.')
      return
    }
    setSaving(true)
    try {
      const result = await AgentService.update(agent.agentId, {
        ...agentToInsertInfo(agent),
        // Vazio volta ao padrão (a API grava nulo).
        widgetColor: colorTrimmed === '' ? '' : colorTrimmed.toLowerCase(),
        widgetAvatarStyle: avatarStyle,
        widgetAllowClose: allowClose,
        widgetGreeting: greeting.trim(),
      })
      if (result.sucesso) {
        toast.success('Aparência salva. O site mostra a nova aparência em até 1 minuto.')
        await loadAgents()
      } else {
        toast.error(result.mensagem || 'Erro ao salvar a aparência')
      }
    } catch {
      toast.error('Erro de rede ao salvar a aparência')
    } finally {
      setSaving(false)
    }
  }

  return (
    <Card as="section" aria-labelledby="agente-aparencia-titulo">
      <CardHeader
        titleId="agente-aparencia-titulo"
        icon="globe"
        title="Aparência e instalação"
        subtitle="Como o agente aparece no seu site. Mudou aqui, muda no site, sem trocar o código."
      />

      {/* 1. Instalar no seu site (todos os membros) */}
      <div className="flex flex-col gap-2">
        <h3 id="agente-instalar-titulo" className="flex items-center gap-1.5 text-[14px] font-semibold text-ink">
          <AdminIcon name="link" className="h-4 w-4 text-ava-700" />
          Instalar no seu site
        </h3>
        <p className="m-0 text-[13px] text-ink-2">
          Copie o código abaixo e cole antes de <code className="font-ui-mono text-[12.5px]">&lt;/body&gt;</code> em todas
          as páginas onde o agente deve aparecer. A aparência é sempre a definida aqui.
        </p>
        <div className="flex flex-col gap-2 rounded-xl border border-gray-200 bg-gray-50 p-2 sm:flex-row sm:items-start">
          <textarea
            ref={codeRef}
            readOnly
            rows={2}
            value={installCode}
            aria-labelledby="agente-instalar-titulo"
            spellCheck={false}
            onFocus={(event) => event.currentTarget.select()}
            className="min-h-[52px] w-full flex-1 resize-none border-0 bg-transparent px-2 py-1.5 font-ui-mono text-[12.5px] leading-relaxed text-ink [overflow-wrap:anywhere] focus:outline-none"
          />
          <Button size="sm" icon="copy" onClick={handleCopy} aria-label="Copiar código de instalação">
            Copiar
          </Button>
        </div>
      </div>

      {/* 2. Aparência */}
      <CardSection>
        <h3 className="mb-4 text-[14px] font-semibold text-ink">Aparência</h3>
        <fieldset disabled={readOnly} className="m-0 flex min-w-0 flex-col gap-5 border-0 p-0">
          <Field
            id="agente-cor"
            label="Cor do chat"
            hint="Cabeçalho, balão, mensagens do visitante e botões. O texto sobre a cor fica claro ou escuro para ser legível."
            error={colorError}
            labelAside={
              <button
                type="button"
                onClick={() => setColorText('')}
                disabled={colorTrimmed === ''}
                className="text-[12.5px] font-medium text-ava-700 underline-offset-2 hover:underline disabled:cursor-default disabled:text-ink-3 disabled:no-underline"
              >
                Restaurar padrão
              </button>
            }
          >
            <div className="flex flex-wrap items-center gap-3">
              <input
                type="color"
                aria-label="Seletor de cor"
                value={previewColor}
                onChange={handlePicker}
                className="h-10 w-12 flex-none cursor-pointer rounded-lg border border-gray-200 bg-white p-1"
              />
              <Input
                type="text"
                mono
                value={colorText}
                placeholder={DEFAULT_WIDGET_COLOR}
                maxLength={7}
                onChange={(event) => setColorText(event.target.value)}
                className="w-[120px]"
              />
              <div role="group" aria-label="Sugestões de cor" className="flex flex-wrap gap-2">
                {COLOR_SUGGESTIONS.map((suggestion) => {
                  const active = previewColor === suggestion.hex
                  return (
                    <button
                      key={suggestion.hex}
                      type="button"
                      title={suggestion.name}
                      aria-label={suggestion.name}
                      aria-pressed={active}
                      onClick={() => setColorText(suggestion.hex === DEFAULT_WIDGET_COLOR ? '' : suggestion.hex)}
                      className={cx(
                        'h-8 w-8 rounded-full ring-offset-2 transition-shadow focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600',
                        active ? 'ring-2 ring-ink' : 'ring-1 ring-gray-200 hover:ring-gray-400',
                      )}
                      style={{ backgroundColor: suggestion.hex }}
                    />
                  )
                })}
              </div>
            </div>
          </Field>

          <fieldset className="m-0 min-w-0 border-0 p-0">
            <legend className="mb-2 p-0 text-[13px] font-medium text-ink">Estilo do avatar</legend>
            <div className="grid grid-cols-1 gap-2.5 md:grid-cols-3" style={widgetCssVars(previewColor)}>
              {STYLE_OPTIONS.map((option) => (
                <label
                  key={option.value}
                  className={cx(
                    'flex min-h-11 cursor-pointer items-center gap-3 rounded-xl border border-gray-200 p-3 transition-colors motion-reduce:transition-none',
                    'hover:border-ava-200 has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]',
                    'has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600',
                    'has-disabled:cursor-not-allowed has-disabled:opacity-70',
                  )}
                >
                  <input
                    type="radio"
                    name="agente-estilo-avatar"
                    checked={avatarStyle === option.value}
                    onChange={() => setAvatarStyle(option.value)}
                    className="sr-only"
                  />
                  <StyleThumb style={option.value} />
                  <span className="min-w-0">
                    <b className="block text-[13.5px] font-semibold text-ink">{option.title}</b>
                    <span className="mt-0.5 block text-[12.5px] text-ink-2">{option.description}</span>
                  </span>
                </label>
              ))}
            </div>
          </fieldset>

          <div className="flex items-start justify-between gap-4">
            <div className="min-w-0">
              <span id="agente-fechar-rotulo" className="block text-[13px] font-medium text-ink">
                Permitir que o visitante feche o agente
              </span>
              <span id="agente-fechar-ajuda" className="mt-0.5 block text-[12.5px] text-ink-3">
                Mostra um × no avatar. Fechado, o agente só volta numa nova visita.
              </span>
            </div>
            <Switch
              checked={allowClose}
              onChange={() => setAllowClose((value) => !value)}
              disabled={readOnly}
              labelledBy="agente-fechar-rotulo"
              describedBy="agente-fechar-ajuda"
            />
          </div>

          <Field
            id="agente-mensagem-balao"
            label="Mensagem do balão"
            hint="Aparece ao lado do avatar e abre a conversa. Vazio usa a mensagem padrão."
            error={greetingError}
            footer={<CharCounter value={greetingLength} max={GREETING_MAX} />}
          >
            <Input
              type="text"
              value={greeting}
              placeholder={DEFAULT_GREETING}
              maxLength={GREETING_MAX + 20}
              onChange={(event) => setGreeting(event.target.value)}
            />
          </Field>
        </fieldset>

        <div className="mt-1">
          <AgentImageField agent={agent} />
        </div>
      </CardSection>

      {/* 3. Prévia (sem salvar) */}
      <CardSection>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-[14px] font-semibold text-ink">Prévia</h3>
          <Button size="sm" icon={previewOpen ? 'x' : 'chat'} onClick={() => setPreviewOpen((open) => !open)}>
            {previewOpen ? 'Fechar conversa' : 'Abrir conversa'}
          </Button>
        </div>
        <div
          role="group"
          aria-label="Prévia do agente no seu site"
          className="relative h-[340px] overflow-hidden rounded-xl border border-gray-200 bg-[#f7f8fb]"
          style={widgetCssVars(previewColor)}
        >
          {/* Página de exemplo */}
          <div aria-hidden="true" className="flex flex-col gap-2.5 p-5">
            <div className="mb-2 h-3 w-24 rounded-full bg-gray-300" />
            <div className="h-2.5 w-3/4 rounded-full bg-gray-200" />
            <div className="h-2.5 w-2/3 rounded-full bg-gray-200" />
            <div className="h-2.5 w-1/2 rounded-full bg-gray-200" />
            <div className="mt-3 h-16 w-1/2 rounded-lg bg-gray-200/70" />
            <div className="h-2.5 w-3/5 rounded-full bg-gray-200" />
            <div className="h-2.5 w-2/5 rounded-full bg-gray-200" />
          </div>

          {previewOpen ? (
            <div className="absolute right-4 bottom-4 flex w-[260px] max-w-[calc(100%-2rem)] flex-col overflow-hidden rounded-xl bg-white shadow-xl ring-1 ring-gray-200">
              <div className="flex items-center gap-2 px-3 py-2.5" style={{ backgroundColor: AVA_PRIMARY, color: AVA_ON_PRIMARY }}>
                <img src={avatarSrc} alt="" className="h-7 w-7 rounded-full bg-white/20 object-cover" />
                <span className="truncate text-[13px] font-semibold">{displayName}</span>
              </div>
              <div className="px-3 pt-3 text-[13px]">
                <MessageBubble role="assistant" content={previewGreeting} agentAvatar={avatarSrc} />
                <MessageBubble role="user" content="Oi! Quero saber mais." />
              </div>
            </div>
          ) : (
            <div className="absolute right-4 bottom-0">
              <AvatarBubble
                preview
                message={previewGreeting}
                onClick={() => setPreviewOpen(true)}
                isOpen={false}
                avatarSrc={avatarSrc}
                agentName={displayName}
                variant={STYLE_TO_VARIANT[avatarStyle]}
                onClose={allowClose ? () => undefined : undefined}
              />
            </div>
          )}
        </div>
        <p className="mt-2 text-[12.5px] text-ink-3">A prévia muda na hora; o site só muda depois de salvar.</p>
      </CardSection>

      <CardFooter note="O código de instalação não muda quando você altera a aparência.">
        <Button type="button" variant="primary" loading={saving} onClick={handleSave} disabled={Boolean(colorError || greetingError)}>
          {saving ? 'Salvando...' : 'Salvar aparência'}
        </Button>
      </CardFooter>
    </Card>
  )
}

export default AgentAppearanceSection
