import type { TokenPackPriceInfo } from '../../../../types/payment'
import { PAYMENT_UNAVAILABLE_MESSAGE } from '../../../../hooks/useCheckout'
import { formatTokenAmount } from '../../plans/planFormat'
import Alert from '../../ui/Alert'
import Button, { ButtonLink } from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import RadioCardGroup from '../../ui/RadioCardGroup'
import { formatBrl } from '../paymentFormat'
import { CHECKOUT_STEP_TITLE_ID, exchangeNoteOf } from './checkoutParams'

interface CheckoutPackStepProps {
  /** `catalog.tokenPacks`. */
  packs: number[]
  priceOf: (tokens: number) => TokenPackPriceInfo | undefined
  tokens: number
  onSelect: (tokens: number) => void
  paymentsEnabled: boolean
  cancelTo: string
  onContinue: () => void
}

/** "5 milhões de tokens" / "500.000 tokens". */
const packTitle = (tokens: number) => `${formatTokenAmount(tokens)}${tokens >= 1_000_000 ? ' de' : ''} tokens`

/** Passo 1 dos tokens: "Pacote de tokens" (design/plan-wizard §5.1-T). */
const CheckoutPackStep = ({ packs, priceOf, tokens, onSelect, paymentsEnabled, cancelTo, onContinue }: CheckoutPackStepProps) => {
  const selected = priceOf(tokens)
  const unavailable = selected != null && !selected.available
  const canContinue = paymentsEnabled && selected != null && !unavailable

  return (
    <Card as="section" aria-labelledby={CHECKOUT_STEP_TITLE_ID}>
      <CardHeader
        titleId={CHECKOUT_STEP_TITLE_ID}
        titleFocusable
        icon="spark"
        title="Pacote de tokens"
        subtitle="Somam ao saldo e valem por 30 dias a partir da compra. Os tokens que vencem primeiro são usados antes."
      />

      <div className="flex flex-col gap-3.5">
        {!paymentsEnabled && <Alert tone="warn">{PAYMENT_UNAVAILABLE_MESSAGE}</Alert>}
        {paymentsEnabled && unavailable && (
          <Alert tone="warn">{selected?.unavailableReason ?? 'Pacote indisponível para pagamento.'}</Alert>
        )}

        <RadioCardGroup<number>
          name="checkout-pacote"
          legend="Pacote"
          hideLegend
          columns={3}
          value={tokens}
          onChange={onSelect}
          options={packs.map((pack) => {
            const price = priceOf(pack)
            const off = price != null && !price.available
            const note = exchangeNoteOf(price)
            return {
              value: pack,
              title: packTitle(pack),
              disabled: off,
              description: (
                <>
                  <span className={`block font-ui-mono text-[13px] font-semibold tabular-nums ${off ? 'text-ink-3' : 'text-ink'}`}>
                    {price ? formatBrl(price.priceBrl) : '—'}
                  </span>
                  <span className="block text-[12px] text-ink-3">
                    {off ? (price?.unavailableReason ?? 'Pacote indisponível para pagamento.') : note}
                  </span>
                </>
              ),
            }
          })}
        />
      </div>

      <CardFooter>
        <ButtonLink to={cancelTo} variant="ghost" className="mr-auto max-md:mr-0">
          Cancelar
        </ButtonLink>
        <Button variant="primary" size="lg" onClick={onContinue} disabled={!canContinue}>
          Continuar
        </Button>
      </CardFooter>
    </Card>
  )
}

export default CheckoutPackStep
