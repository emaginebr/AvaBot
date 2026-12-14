import { useState } from 'react'
import type { FormEvent } from 'react'
import type { ChatLimitInfo, ChatLimitKey, ChatProtectionInfo } from '../../../types/aiConfig'
import Button from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import StatusBadge from '../ui/StatusBadge'

const TITLE_ID = 'seguranca-limites-titulo'

const LABELS: Record<ChatLimitKey, { label: string; hint: string }> = {
  questions_per_minute: {
    label: 'Perguntas por minuto, por conversa',
    hint: 'No site. Acima disso, o visitante espera um pouco.',
  },
  questions_per_session: {
    label: 'Perguntas por conversa',
    hint: 'No site. Depois disso, é preciso abrir outra conversa.',
  },
  sessions_per_hour_per_origin: {
    label: 'Conversas novas por hora, da mesma origem',
    hint: 'Visitantes da mesma rede dividem este limite.',
  },
  connections_per_origin: {
    label: 'Conexões ao mesmo tempo, da mesma origem',
    hint: 'Abas abertas com o chat, da mesma rede.',
  },
  messages_per_minute_per_contact: {
    label: 'Mensagens por minuto, por contato',
    hint: 'No Telegram e no WhatsApp.',
  },
}

interface LimitRowProps {
  limit: ChatLimitInfo
  canEdit: boolean
  saving: boolean
  onSave: (key: ChatLimitKey, value: number | null) => void
}

const LimitRow = ({ limit, canEdit, saving, onSave }: LimitRowProps) => {
  const [value, setValue] = useState(String(limit.value))
  const parsed = Number(value)
  const valid = Number.isInteger(parsed) && parsed >= limit.min && parsed <= limit.max
  const changed = valid && parsed !== limit.value
  const { label, hint } = LABELS[limit.key]
  const id = `limite-${limit.key}`

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (changed) onSave(limit.key, parsed)
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-wrap items-end gap-3">
      <Field
        id={id}
        label={label}
        hint={`${hint} Entre ${limit.min} e ${limit.max}. Padrão: ${limit.defaultValue}.`}
        error={value !== '' && !valid ? `Informe um número inteiro de ${limit.min} a ${limit.max}.` : undefined}
        className="w-[320px]"
      >
        <Input
          type="number"
          min={limit.min}
          max={limit.max}
          step={1}
          inputMode="numeric"
          value={value}
          disabled={!canEdit || saving}
          onChange={(e) => setValue(e.target.value)}
        />
      </Field>
      <div className="flex items-center gap-2 pb-[22px]">
        {limit.isDefault && <StatusBadge tone="idle" label="Padrão" />}
        {canEdit && (
          <>
            <Button type="submit" variant="primary" loading={saving} disabled={!changed}>
              Salvar
            </Button>
            {!limit.isDefault && (
              <Button type="button" disabled={saving} onClick={() => onSave(limit.key, null)}>
                Voltar ao padrão ({limit.defaultValue})
              </Button>
            )}
          </>
        )}
      </div>
    </form>
  )
}

interface ChatLimitsCardProps {
  info: ChatProtectionInfo
  saving: boolean
  onSave: (key: ChatLimitKey, value: number | null) => void
}

/**
 * Feature 041 (US1): limites do atendimento do agente. Só o dono altera; cada limite tem faixa fixa (não dá para
 * desligar) e pode voltar ao padrão.
 */
const ChatLimitsCard = ({ info, saving, onSave }: ChatLimitsCardProps) => (
  <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
    <CardHeader
      titleId={TITLE_ID}
      icon="shield"
      title="Limites do atendimento"
      subtitle="Protegem o agente contra perguntas em excesso. Valem para o site, o Telegram e o WhatsApp; o chat de teste do painel não é limitado."
    />
    <CardSection>
      <div className="flex flex-col gap-2">
        {info.limits.map((limit) => (
          <LimitRow
            key={`${limit.key}:${limit.value}`}
            limit={limit}
            canEdit={info.canEdit}
            saving={saving}
            onSave={onSave}
          />
        ))}
      </div>
      {!info.canEdit && <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente altera os limites.</p>}
    </CardSection>
  </Card>
)

export default ChatLimitsCard
