import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { toast } from 'sonner'
import { AiConfigService } from '../../../Services/AiConfigService'
import type { ChatBlocksPeriodInfo, ChatBlocksSummaryInfo, ChatProtectionInfo } from '../../../types/aiConfig'
import { formatTokens } from '../ai/quotaFormat'
import Button from '../ui/Button'
import { Card, CardHeader, CardSection } from '../ui/Card'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import { ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'

const TITLE_ID = 'tokens-protecao-titulo'
const FAILURE_MESSAGE = 'Não foi possível carregar a proteção do atendimento'

const REASON_LABELS: Record<string, string> = {
  rate: 'Perguntas seguidas demais',
  session_total: 'Limite da conversa',
  size: 'Pergunta longa demais',
  daily_cap: 'Teto diário',
  balance: 'Sem saldo',
  sessions_per_origin: 'Conversas novas demais',
  connections: 'Conexões simultâneas demais',
}

const CHANNEL_LABELS: Record<string, string> = {
  web: 'Site',
  widget: 'Site',
  telegram: 'Telegram',
  whatsapp: 'WhatsApp',
  panel: 'Painel',
}

/** Soma por rótulo (site e widget viram "Site"), do maior para o menor. */
const labeled = (values: Record<string, number>, labels: Record<string, string>) => {
  const totals = new Map<string, number>()
  for (const [key, count] of Object.entries(values)) {
    const label = labels[key] ?? key
    totals.set(label, (totals.get(label) ?? 0) + count)
  }
  return [...totals.entries()].sort((a, b) => b[1] - a[1])
}

const BlocksPeriod = ({ title, period }: { title: string; period: ChatBlocksPeriodInfo }) => (
  <div className="min-w-0">
    <p className="m-0 text-[12.5px] font-medium text-ink-3">{title}</p>
    <p className="m-0 mt-1 font-brand text-[22px] font-semibold tabular-nums text-ink">{formatTokens(period.total)}</p>
    {period.total > 0 && (
      <ul className="m-0 mt-2 flex list-none flex-col gap-1 p-0 text-[13px] text-ink-2">
        {labeled(period.byReason, REASON_LABELS).map(([label, count]) => (
          <li key={label} className="flex justify-between gap-3">
            <span>{label}</span>
            <span className="tabular-nums">{formatTokens(count)}</span>
          </li>
        ))}
        <li className="mt-1 text-[12px] text-ink-3">
          {labeled(period.byChannel, CHANNEL_LABELS).map(([label, count]) => `${label}: ${formatTokens(count)}`).join(' · ')}
        </li>
      </ul>
    )}
  </div>
)

interface ChatProtectionCardProps {
  agentId: number
}

/**
 * Feature 040 (US4/US6): teto diário do atendimento público (site, Telegram e WhatsApp) e as perguntas
 * bloqueadas. Só o dono altera o teto; o teto não pode ser desligado (1% a 100% da cota mensal).
 */
const ChatProtectionCard = ({ agentId }: ChatProtectionCardProps) => {
  const [info, setInfo] = useState<ChatProtectionInfo | null>(null)
  const [blocks, setBlocks] = useState<ChatBlocksSummaryInfo | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [percent, setPercent] = useState('')
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let alive = true
    Promise.all([AiConfigService.getChatProtection(agentId), AiConfigService.getChatBlocks(agentId, 30)])
      .then(([protection, blockSummary]) => {
        if (!alive) return
        if (!protection.sucesso || !protection.dados) {
          setError(protection.mensagem || FAILURE_MESSAGE)
          return
        }
        setError(null)
        setInfo(protection.dados)
        setPercent(String(protection.dados.dailyCapPercent))
        setBlocks(blockSummary.sucesso ? blockSummary.dados : null)
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[ChatProtectionCard] falha ao carregar:', err)
        setError(FAILURE_MESSAGE)
      })
    return () => {
      alive = false
    }
  }, [agentId, reload])

  const save = async (value: number | null) => {
    setSaving(true)
    try {
      const result = await AiConfigService.updateChatProtection(agentId, value)
      if (result.sucesso && result.dados) {
        setInfo(result.dados)
        setPercent(String(result.dados.dailyCapPercent))
        toast.success(value == null ? 'Teto diário voltou ao padrão' : 'Teto diário salvo')
      } else {
        toast.error(result.mensagem || 'Não foi possível salvar o teto diário')
      }
    } finally {
      setSaving(false)
    }
  }

  const parsed = Number(percent)
  const valid = Number.isInteger(parsed) && parsed >= 1 && parsed <= 100

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (valid) void save(parsed)
  }

  return (
    <Card as="section" aria-labelledby={TITLE_ID} className="min-w-0">
      <CardHeader
        titleId={TITLE_ID}
        icon="shield"
        title="Proteção do atendimento"
        subtitle="Limita o gasto diário do atendimento no site, no Telegram e no WhatsApp. O chat de teste do painel não entra no teto."
      />
      {error ? (
        <ErrorState description={error} onRetry={() => setReload((n) => n + 1)} />
      ) : !info ? (
        <LoadingState rows={2} />
      ) : (
        <>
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
                    <Button type="button" disabled={saving} onClick={() => void save(null)}>
                      Voltar ao padrão ({info.defaultCapPercent}%)
                    </Button>
                  )}
                </div>
              )}
            </form>
            {!info.canEdit && <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente altera o teto.</p>}
          </CardSection>
          {blocks && (
            <CardSection>
              <p className="m-0 mb-3 text-[13.5px] font-semibold text-ink">Perguntas bloqueadas</p>
              <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
                <BlocksPeriod title="Hoje" period={blocks.today} />
                <BlocksPeriod title={`Últimos ${blocks.days} dias`} period={blocks.period} />
              </div>
            </CardSection>
          )}
        </>
      )}
    </Card>
  )
}

export default ChatProtectionCard
