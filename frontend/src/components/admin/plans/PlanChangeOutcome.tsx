import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import { CHANGE_KIND_BADGES, planChangeFacts, planChangeText } from './planFormat'
import type { PlanChangeContext } from './planFormat'

interface PlanChangeOutcomeProps {
  context: PlanChangeContext
  /** id do título (aria-labelledby da seção); muda por uso para não repetir ids. */
  titleId: string
  className?: string
}

/**
 * Feature 035: bloco "O que acontece" (design/spec.md §3.2). Junta o selo do tipo de troca, o texto
 * do caso e os fatos (cobrança agora, quando vale, próxima cobrança). É `aria-live`: a troca de ciclo
 * anuncia o novo caso.
 */
const PlanChangeOutcome = ({ context, titleId, className }: PlanChangeOutcomeProps) => {
  const badge = CHANGE_KIND_BADGES[context.preview.changeKind] ?? CHANGE_KIND_BADGES.current
  const facts = planChangeFacts(context)

  return (
    <section aria-labelledby={titleId} aria-live="polite" className={cx('rounded-xl border border-gray-200 bg-white p-3.5', className)}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 id={titleId} className="m-0 text-sm font-semibold text-ink">
          O que acontece
        </h3>
        <StatusBadge tone={badge.tone} icon={badge.icon} label={badge.label} />
      </div>
      <p className="m-0 mt-1.5 text-[13px] text-ink-2">{planChangeText(context)}</p>
      {facts.length > 0 && (
        <dl className="m-0 mt-2.5 flex flex-wrap gap-x-5 gap-y-1 text-[12.5px]">
          {facts.map((fact) => (
            <div key={fact.label} className="flex gap-1.5">
              <dt className="text-ink-3">{fact.label}</dt>
              <dd className="m-0 font-ui-mono font-medium tabular-nums text-ink">{fact.value}</dd>
            </div>
          ))}
        </dl>
      )}
    </section>
  )
}

export default PlanChangeOutcome
