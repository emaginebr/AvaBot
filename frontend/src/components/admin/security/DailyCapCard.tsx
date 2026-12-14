import { useState } from 'react'
import type { FormEvent } from 'react'
import type { ChatProtectionInfo } from '../../../types/aiConfig'
import { formatTokens } from '../ai/quotaFormat'
import Button from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import StatusBadge from '../ui/StatusBadge'

const TITLE_ID = 'seguranca-teto-titulo'

interface DailyCapCardProps {
  info: ChatProtectionInfo
  saving: boolean
  onSave: (dailyCapPercent: number | null) => void
}

/**
 * Feature 040 (US4), movido para "Segurança" na feature 041: teto diário do atendimento público. Só o dono altera;
 * o teto não pode ser desligado (1% a 100% da cota mensal).
 */
const DailyCapCard = ({ info, saving, onSave }: DailyCapCardProps) => {
  const [percent, setPercent] = useState(String(info.dailyCapPercent))
  const parsed = Number(percent)
  const valid = Number.isInteger(parsed) && parsed >= 1 && parsed <= 100

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (valid) onSave(parsed)
  }

  return (
    <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
      <CardHeader
        titleId={TITLE_ID}
        icon="database"
        title="Teto diário de tokens"
        subtitle="Limita o gasto diário do atendimento no site, no Telegram e no WhatsApp. O chat de teste do painel não entra no teto."
      />
      <CardSection>
        <p className="m-0 flex flex-wrap items-baseline gap-x-2">
          <strong className="font-brand text-[22px] font-semibold tabular-nums text-ink">
            {formatTokens(info.todayPublicTokens)}
          </strong>
          <span className="text-[14px] text-ink-3">de {formatTokens(info.dailyCapTokens)} tokens usados hoje</span>
        </p>
        {info.capReachedToday && (
          <StatusBadge
            tone="err"
            icon="alert"
            label="Teto atingido: o atendimento público volta à meia-noite"
            className="mt-2 text-left items-start! whitespace-normal!"
          />
        )}
      </CardSection>
      <CardSection>
        <form onSubmit={handleSubmit} className="flex flex-wrap items-end gap-3">
          <Field
            id="teto-diario"
            label="Teto diário (% da cota mensal do plano)"
            hint={`Entre 1% e 100%. Padrão: ${info.defaultCapPercent}%.`}
            error={percent !== '' && !valid ? 'Informe um número inteiro de 1 a 100.' : undefined}
            className="w-[260px]"
          >
            <Input
              type="number"
              min={1}
              max={100}
              step={1}
              inputMode="numeric"
              value={percent}
              disabled={!info.canEdit || saving}
              onChange={(e) => setPercent(e.target.value)}
            />
          </Field>
          {info.canEdit && (
            <div className="flex gap-2 pb-[22px]">
              <Button type="submit" variant="primary" loading={saving} disabled={!valid}>
                Salvar
              </Button>
              {!info.isDefaultCap && (
                <Button type="button" disabled={saving} onClick={() => onSave(null)}>
                  Voltar ao padrão ({info.defaultCapPercent}%)
                </Button>
              )}
            </div>
          )}
        </form>
        {!info.canEdit && <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente altera o teto.</p>}
      </CardSection>
    </Card>
  )
}

export default DailyCapCard
