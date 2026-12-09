import AdminIcon from '../AdminIcon'
import { cx } from '../ui/cx'

export type WizardStep = 1 | 2 | 3

const WIZARD_STEPS =['Dados básicos', 'Selecionar plano', 'Pagamento'] as const

export interface WizardStepperProps {
  current: WizardStep
  done: number[]
  /** O Gratuito está selecionado: a etapa 3 aparece como "Grátis: sem pagamento". */
  paymentSkipped?: boolean
}

/**
 * Etapas do wizard "Crie seu agente" no topo (feature 036, design/first-agent-wizard §1). Não é
 * navegação: as etapas não são clicáveis. Versão de desktop (a partir de md).
 */
export const WizardStepper = ({ current, done, paymentSkipped = false }: WizardStepperProps) => (
  <nav aria-label="Etapas da criação do agente" className="mx-auto max-md:hidden">
    <ol className="m-0 flex list-none items-center gap-2 p-0">
      {WIZARD_STEPS.map((label, i) => {
        const n = i + 1
        const isDone = done.includes(n)
        const isCurrent = n === current
        const skipped = paymentSkipped && n === 3 && !isDone && !isCurrent
        const srSuffix = isDone ? ', concluída' : isCurrent ? ', etapa atual' : skipped ? ', não é necessária' : ', não iniciada'
        return (
          <li key={label} className="flex items-center gap-2">
            <span aria-current={isCurrent ? 'step' : undefined} className="flex min-h-11 items-center gap-2 px-1">
              <span
                className={cx(
                  'grid h-7 w-7 flex-none place-items-center rounded-full text-[12.5px] font-semibold',
                  isDone && 'bg-ok text-white',
                  !isDone && isCurrent && 'border-2 border-ava-600 bg-white text-ava-700 shadow-[0_0_0_4px_var(--color-ava-100)]',
                  !isDone && !isCurrent && skipped && 'border border-dashed border-gray-300 bg-white text-ink-3',
                  !isDone && !isCurrent && !skipped && 'border border-gray-300 bg-white text-ink-3',
                )}
              >
                {isDone ? <AdminIcon name="check" className="h-3.5 w-3.5" /> : n}
              </span>
              <span className="flex flex-col leading-tight">
                <span
                  className={cx(
                    'text-[13px]',
                    isCurrent ? 'font-semibold text-ink' : isDone ? 'font-medium text-ink' : 'font-medium text-ink-3',
                  )}
                >
                  {label}
                  <span className="sr-only">{srSuffix}</span>
                </span>
                {skipped && <span className="text-[11.5px] font-medium text-ok">Grátis: sem pagamento</span>}
              </span>
            </span>
            {n < 3 && <span aria-hidden="true" className={cx('h-0.5 w-10 rounded-full', isDone ? 'bg-ok' : 'bg-gray-200')} />}
          </li>
        )
      })}
    </ol>
  </nav>
)

/** Versão do celular: "Etapa n de 3", o nome da etapa e uma barra de 3 segmentos. */
export const WizardStepperMobile = ({ current, done, paymentSkipped = false }: WizardStepperProps) => (
  <div className="px-4 pb-3 md:hidden">
    <p className="m-0 text-[12px] font-medium text-ink-3">Etapa {current} de 3</p>
    <p className="m-0 font-brand text-[15px] font-semibold text-ink">
      {WIZARD_STEPS[current - 1]}
      {paymentSkipped && current === 2 && (
        <span className="ml-1 text-[12px] font-medium text-ok">· Pagamento: grátis, sem pagamento</span>
      )}
    </p>
    <div aria-hidden="true" className="mt-2 grid grid-cols-3 gap-1.5">
      {[1, 2, 3].map((n) => (
        <span
          key={n}
          className={cx(
            'h-1.5 rounded-full',
            done.includes(n)
              ? 'bg-ok'
              : n === current
                ? 'bg-ava-600'
                : paymentSkipped && n === 3
                  ? 'border border-dashed border-gray-300'
                  : 'bg-gray-200',
          )}
        />
      ))}
    </div>
  </div>
)
