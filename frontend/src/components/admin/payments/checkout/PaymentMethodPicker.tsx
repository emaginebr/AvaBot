import type { PaymentMethod } from '../../../../types/payment'
import { PAYMENT_METHODS, PAYMENT_METHOD_LABELS } from '../../../../types/payment'
import AdminIcon from '../../AdminIcon'
import type { AdminIconName } from '../../AdminIcon'
import { cx } from '../../ui/cx'
import { methodTitleId } from './checkoutParams'

interface PaymentMethodPickerProps {
  /** Forma marcada (a primeira disponível, se a escolhida não estiver). */
  value: PaymentMethod | null
  /** Formas ligadas no catálogo (`catalog.payments.methods`). */
  available: readonly PaymentMethod[]
  onChange: (method: PaymentMethod) => void
  /** Assinatura ou tokens (muda a descrição do cartão). */
  kind: 'subscription' | 'tokens'
  /** Durante um envio. */
  disabled?: boolean
}

const ICONS: Record<PaymentMethod, AdminIconName> = { pix: 'qr', boleto: 'file', credit_card: 'card' }

const descriptionOf = (method: PaymentMethod, kind: 'subscription' | 'tokens') => {
  if (method === 'pix') return 'Confirmação em poucos segundos.'
  if (method === 'boleto') return 'Compensação em até 3 dias úteis.'
  return kind === 'subscription' ? 'Aprovação na hora. As próximas cobranças usam este cartão.' : 'Aprovação na hora.'
}

/**
 * Forma de pagamento em cartões de rádio (design/plan-wizard §6.4). A forma indisponível fica
 * desabilitada com o motivo visível. Setas do teclado trocam a forma (rádio nativo).
 */
const PaymentMethodPicker = ({ value, available, onChange, kind, disabled = false }: PaymentMethodPickerProps) => (
  <fieldset disabled={disabled} className="m-0 min-w-0 border-0 p-0">
    <legend className="sr-only">Forma de pagamento</legend>
    <div className="@container">
      <div className="grid grid-cols-1 gap-2.5 @2xl:grid-cols-3">
        {PAYMENT_METHODS.map((method) => {
          const off = !available.includes(method)
          const checked = value === method
          const descriptionId = `checkout-forma-${method}-descricao`
          return (
            <label
              key={method}
              className={cx(
                'relative flex min-h-11 items-start gap-3 rounded-xl border p-3.5 transition-colors motion-reduce:transition-none',
                'has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600',
                off
                  ? 'cursor-not-allowed border-gray-200 bg-gray-50'
                  : cx(
                      'border-gray-200',
                      disabled ? 'cursor-not-allowed' : 'cursor-pointer hover:border-ava-200',
                      'has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]',
                    ),
              )}
            >
              <span
                aria-hidden="true"
                className={cx(
                  'grid h-9 w-9 flex-none place-items-center rounded-[10px] text-ava-700',
                  checked && !off ? 'bg-white' : 'bg-ava-50',
                  off && 'text-ink-3',
                )}
              >
                <AdminIcon name={ICONS[method]} className="h-[18px] w-[18px]" />
              </span>
              <span className="min-w-0 flex-1">
                <b id={methodTitleId(method)} className={cx('block text-[13.5px] font-semibold', off ? 'text-ink-3' : 'text-ink')}>
                  {PAYMENT_METHOD_LABELS[method]}
                </b>
                <span id={descriptionId} className="mt-0.5 block text-[12.5px] text-ink-2">
                  {off ? `${PAYMENT_METHOD_LABELS[method]} indisponível no momento.` : descriptionOf(method, kind)}
                </span>
              </span>
              <input
                type="radio"
                name="checkout-forma"
                value={method}
                checked={checked}
                disabled={off}
                onChange={() => onChange(method)}
                aria-describedby={descriptionId}
                className="m-0 mt-0.5 h-[18px] w-[18px] flex-none accent-ava-600 focus:outline-none"
              />
            </label>
          )
        })}
      </div>
    </div>
  </fieldset>
)

export default PaymentMethodPicker
