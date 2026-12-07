import type { BillingCycle } from '../../../types/plan'
import SegmentedControl from '../ui/SegmentedControl'
import { cx } from '../ui/cx'

interface CycleToggleProps {
  cycle: BillingCycle
  onChange: (cycle: BillingCycle) => void
  /** Desconto do anual em %; 0 mostra só "Anual". */
  discount: number
}

/**
 * Alternância mensal/anual dos preços (vai no `actions` do `CardHeader`). A região viva anuncia
 * o ciclo exibido quando ele muda; o foco continua no botão do segmento.
 */
const CycleToggle = ({ cycle, onChange, discount }: CycleToggleProps) => (
  <>
    <SegmentedControl<BillingCycle>
      label="Ciclo de cobrança"
      value={cycle}
      onChange={onChange}
      options={[
        { value: 'monthly', label: 'Mensal' },
        {
          value: 'annual',
          label:
            discount > 0 ? (
              <span className="inline-flex items-center gap-1.5">
                Anual
                <span
                  className={cx(
                    'rounded-full px-[7px] py-px text-[11px] font-semibold',
                    cycle === 'annual' ? 'bg-white/20 text-white' : 'bg-ok-bg text-ok',
                  )}
                >
                  −{discount}%
                </span>
                <span className="sr-only"> de desconto</span>
              </span>
            ) : (
              'Anual'
            ),
        },
      ]}
    />
    <p className="sr-only" aria-live="polite">
      {cycle === 'annual' ? 'Mostrando preços do ciclo anual.' : 'Mostrando preços do ciclo mensal.'}
    </p>
  </>
)

export default CycleToggle
