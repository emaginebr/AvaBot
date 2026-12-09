import type { BillingCycle } from '../../../types/plan'
import SegmentedControl from '../ui/SegmentedControl'
import { cx } from '../ui/cx'

interface CycleToggleProps {
  cycle: BillingCycle
  onChange: (cycle: BillingCycle) => void
  /** Desconto do anual em %; 0 mostra só "Anual". */
  discount: number
  /**
   * Selo do anual: `short` ("−20%", painel) ou `long` ("economize 20%", página principal e wizard
   * do primeiro agente, feature 036).
   */
  discountLabel?: 'short' | 'long'
}

/**
 * Alternância mensal/anual dos preços (vai no `actions` do `CardHeader`). A região viva anuncia
 * o ciclo exibido quando ele muda; o foco continua no botão do segmento.
 */
const CycleToggle = ({ cycle, onChange, discount, discountLabel = 'short' }: CycleToggleProps) => (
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
                  {discountLabel === 'long' ? `economize ${discount}%` : `−${discount}%`}
                </span>
                {discountLabel === 'short' && <span className="sr-only"> de desconto</span>}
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
