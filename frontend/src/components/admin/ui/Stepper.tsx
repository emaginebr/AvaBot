import AdminIcon from '../AdminIcon'
import { cx } from './cx'

export interface StepperStep {
  id: string
  /** Rótulo curto no indicador ("Plano"). */
  label: string
  /** Nome completo do passo, usado na visão do celular ("Plano e ciclo"); padrão: `label`. */
  title?: string
  /** Legenda abaixo do rótulo ("Já informado", "PIX"). */
  hint?: string
}

interface StepperProps {
  steps: StepperStep[]
  /** id do passo atual. */
  current: string
  /** ids concluídos. */
  completed: string[]
  /** ids concluídos que aceitam clique (antes da cobrança ser criada). */
  navigable: string[]
  onSelect: (id: string) => void
  /** Durante um envio. */
  disabled?: boolean
  label?: string
  /** id do contêiner (alvo da rolagem ao trocar de passo). */
  id?: string
}

const FOCUS = 'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600'

/**
 * Etapas de um fluxo (design/plan-wizard/spec.md §6.1): `nav` + `ol`, `aria-current="step"` no atual
 * e o estado em texto para leitores de tela. No celular, só "Passo X de N" com uma barra de
 * segmentos; a lista continua no DOM em `sr-only`.
 */
const Stepper = ({
  steps,
  current,
  completed,
  navigable,
  onSelect,
  disabled = false,
  label = 'Etapas do pagamento',
  id,
}: StepperProps) => {
  const currentIndex = Math.max(0, steps.findIndex((step) => step.id === current))
  const currentStep = steps[currentIndex]
  const isDone = (stepId: string) => completed.includes(stepId)
  // Celular: o link "Voltar para {anterior}" quando o passo anterior aceita clique.
  const previous = [...steps.slice(0, currentIndex)].reverse().find((step) => navigable.includes(step.id) && isDone(step.id))

  return (
    <div id={id} className="rounded-2xl border border-gray-200 bg-white p-4 shadow-card md:px-6">
      <nav aria-label={label}>
        <ol className="m-0 flex list-none items-center gap-3 p-0 max-md:sr-only">
          {steps.map((step, index) => {
            const done = isDone(step.id)
            const isCurrent = step.id === current
            const canClick = done && !isCurrent && navigable.includes(step.id)
            const last = index === steps.length - 1
            const indicator = (
              <span
                aria-hidden="true"
                className={cx(
                  'grid h-8 w-8 flex-none place-items-center rounded-full text-[13px] font-semibold',
                  done
                    ? 'bg-ava-600 text-white'
                    : isCurrent
                      ? 'border-2 border-ava-600 bg-white text-ava-700 shadow-[0_0_0_4px_var(--color-ava-100)]'
                      : 'border border-gray-300 bg-white text-ink-3',
                )}
              >
                {done ? <AdminIcon name="check" className="h-4 w-4" /> : index + 1}
              </span>
            )
            const text = (
              <span
                className={cx(
                  'text-left text-[12.5px] leading-tight',
                  isCurrent ? 'font-semibold text-ink' : done ? 'font-medium text-ink-2' : 'font-medium text-ink-3',
                )}
              >
                {step.label}
                {step.hint && <span className="block text-[11.5px] font-normal text-ink-3">{step.hint}</span>}
                {!canClick && (done || !isCurrent) && <span className="sr-only">{done ? ', concluído' : ', não iniciado'}</span>}
              </span>
            )

            return (
              <li key={step.id} className={cx('flex items-center gap-3', last ? 'flex-none' : 'flex-1')}>
                {canClick ? (
                  <button
                    type="button"
                    onClick={() => onSelect(step.id)}
                    disabled={disabled}
                    aria-label={`${step.label}, concluído. Voltar para este passo.`}
                    className={cx(
                      'flex min-h-11 cursor-pointer items-center gap-2.5 rounded-xl border-0 bg-transparent px-1 hover:bg-ava-50',
                      'disabled:cursor-not-allowed disabled:opacity-60',
                      FOCUS,
                    )}
                  >
                    {indicator}
                    {text}
                  </button>
                ) : (
                  <span aria-current={isCurrent ? 'step' : undefined} className="flex min-h-11 items-center gap-2.5 px-1">
                    {indicator}
                    {text}
                  </span>
                )}
                {!last && (
                  <span
                    aria-hidden="true"
                    className={cx('h-0.5 flex-1 rounded-full', done ? 'bg-ava-600' : 'bg-gray-200')}
                  />
                )}
              </li>
            )
          })}
        </ol>
      </nav>

      <div className="md:hidden">
        <div aria-hidden="true">
          <p className="m-0 text-[12px] font-medium text-ink-3">
            Passo {currentIndex + 1} de {steps.length}
          </p>
          <p className="m-0 font-brand text-[15px] font-semibold text-ink">{currentStep?.title ?? currentStep?.label}</p>
          <div className="mt-2.5 grid gap-1.5" style={{ gridTemplateColumns: `repeat(${steps.length}, minmax(0, 1fr))` }}>
            {steps.map((step, index) => (
              <span
                key={step.id}
                className={cx('h-1.5 rounded-full', index <= currentIndex || isDone(step.id) ? 'bg-ava-600' : 'bg-gray-200')}
              />
            ))}
          </div>
        </div>
        {previous && (
          <button
            type="button"
            onClick={() => onSelect(previous.id)}
            disabled={disabled}
            className={cx(
              'mt-2 inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-lg border-0 bg-transparent px-1 text-[13px] font-medium text-ava-700',
              'hover:underline disabled:cursor-not-allowed disabled:opacity-60',
              FOCUS,
            )}
          >
            <AdminIcon name="back" className="h-4 w-4" />
            Voltar para {previous.label}
          </button>
        )}
      </div>
    </div>
  )
}

export default Stepper
