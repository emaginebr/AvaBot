import type { ReactNode } from 'react'
import type { PlanFeature } from '../../../types/plan'
import { DEFAULT_AGENT_NAME, PLAN_FEATURE_LABELS } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import { formatTokenAmount } from './planFormat'

interface PlanChangeSummaryProps {
  /** preview.lostFeatures */
  lost: PlanFeature[]
  /** Calculado no cliente: no destino e não no atual. */
  gained: PlanFeature[]
  toFree: boolean
  /** Tokens do plano atual (null se não houver dados do plano). */
  fromTokens: number | null
  /** preview.newMonthlyTokens */
  newMonthlyTokens: number
  /** preview.monthlyRemainingAfter */
  monthlyRemainingAfter: number
  /** "R$ 120/mês" ou "Grátis". */
  referencePrice: string
  /** Quando a troca vale (feature 032): na hora, na confirmação do pagamento ou na renovação. */
  intro?: ReactNode
  /** id do bloco "Serão desligados" (aria-describedby da confirmação no checkout). */
  lostId?: string
}

const formatFromTokens = (tokens: number | null) => (tokens == null ? '—' : tokens > 0 ? formatTokenAmount(tokens) : 'Nenhum')
const formatToTokens = (tokens: number) => (tokens > 0 ? formatTokenAmount(tokens) : 'Sem tokens incluídos')

/** Conteúdo da confirmação de troca de plano (docs/design/PLAN_PAGE_SPEC.md §4.5). */
const PlanChangeSummary = ({
  lost,
  gained,
  toFree,
  fromTokens,
  newMonthlyTokens,
  monthlyRemainingAfter,
  referencePrice,
  intro = 'A troca vale na hora.',
  lostId,
}: PlanChangeSummaryProps) => (
  <>
    <span className="text-ink-2">{intro}</span>
    <div className="mt-3 flex flex-col gap-3">
      {lost.length > 0 && (
        <div id={lostId} className="rounded-xl border border-err-line bg-err-bg px-3.5 py-3">
          <b className="mb-1.5 block text-[13px] font-semibold text-[#8a1a12]">Serão desligados</b>
          <ul className="m-0 flex list-none flex-col gap-[5px] p-0 text-[#8a1a12]">
            {lost.map((feature) => (
              <li key={feature} className="flex items-center gap-2">
                <AdminIcon name="x" className="h-3.5 w-3.5" />
                {PLAN_FEATURE_LABELS[feature]}
              </li>
            ))}
          </ul>
        </div>
      )}

      {gained.length > 0 && (
        <div className="rounded-xl border border-[#b6e3cf] bg-ok-bg px-3.5 py-3 text-[#075a3f]">
          <b className="mb-1.5 block text-[13px] font-semibold">Passa a incluir</b>
          <ul className="m-0 flex list-none flex-col gap-[5px] p-0">
            {gained.map((feature) => (
              <li key={feature} className="flex items-center gap-2">
                <AdminIcon name="check" className="h-3.5 w-3.5" />
                {PLAN_FEATURE_LABELS[feature]}
              </li>
            ))}
          </ul>
        </div>
      )}

      {toFree && (
        <p className="m-0 flex gap-2 text-[12.5px] text-[#8a1a12]">
          <AdminIcon name="alert" className="mt-0.5 h-4 w-4" />
          <span>O agente passará a se chamar {DEFAULT_AGENT_NAME}, com a imagem padrão.</span>
        </p>
      )}

      <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-3.5 gap-y-1.5 rounded-xl border border-gray-200 px-3.5 py-2.5">
        <dt className="text-[12.5px] text-ink-3">Tokens a cada 30 dias</dt>
        <dd className="m-0 text-[13px] font-medium text-ink">
          {formatFromTokens(fromTokens)} <span aria-hidden="true">→</span>
          <span className="sr-only"> para </span> {formatToTokens(newMonthlyTokens)}
        </dd>
        <dt className="text-[12.5px] text-ink-3">Saldo do plano neste mês</dt>
        <dd className="m-0 text-[13px] font-medium text-ink">
          <span className="font-ui-mono tabular-nums">{formatTokenAmount(monthlyRemainingAfter)}</span> depois da troca
        </dd>
        <dt className="text-[12.5px] text-ink-3">Valor de referência</dt>
        <dd className="m-0 text-[13px] font-medium text-ink">{referencePrice}</dd>
      </dl>

      {lost.length > 0 && (
        <p className="m-0 flex gap-2 text-[12.5px] text-ink-2">
          <AdminIcon name="shield" className="mt-0.5 h-4 w-4 text-ok" />
          <span>As configurações ficam guardadas e voltam se você mudar de plano de novo. Tokens comprados não mudam.</span>
        </p>
      )}
    </div>
  </>
)

export default PlanChangeSummary
