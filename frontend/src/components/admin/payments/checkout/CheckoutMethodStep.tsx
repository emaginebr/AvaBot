import { useEffect } from 'react'
import type { CheckoutMethodError } from '../../../../hooks/useCheckout'
import { PAYMENT_UNAVAILABLE_MESSAGE } from '../../../../hooks/useCheckout'
import type { CreditCardHolderInfo, CreditCardInfo, PaymentMethod, SavedCardInfo } from '../../../../types/payment'
import AdminIcon from '../../AdminIcon'
import Alert from '../../ui/Alert'
import Button from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import CreditCardForm from '../CreditCardForm'
import type { CardSubmitOutcome } from '../CreditCardForm'
import SavedCardLabel from '../SavedCardLabel'
import SavedCardOption from '../SavedCardOption'
import { formatBrl } from '../paymentFormat'
import PaymentMethodPicker from './PaymentMethodPicker'
import { CHECKOUT_STEP_TITLE_ID, methodTitleId } from './checkoutParams'

const CARD_ID_PREFIX = 'checkout-cartao'
const CARD_FORM_ID = `${CARD_ID_PREFIX}-form`
const CARD_NUMBER_ID = `${CARD_ID_PREFIX}-number`
const CARD_REGION_ID = `${CARD_ID_PREFIX}-regiao`

interface CheckoutMethodStepProps {
  kind: 'subscription' | 'tokens'
  paymentsEnabled: boolean
  available: readonly PaymentMethod[]
  /** Forma marcada (já resolvida para uma disponível). */
  activeMethod: PaymentMethod | null
  onChoose: (method: PaymentMethod) => void
  error: CheckoutMethodError | null
  onRetry: () => void
  /** Pacote indisponível (tokens): motivo do primário desabilitado. */
  blockedReason: string | null
  amount: number | null
  starting: PaymentMethod | null
  cardBusy: boolean
  /** CPF/CNPJ do passo 2 (só em memória) para o titular do cartão. */
  payerCpfCnpj: string
  onStartCharge: (method: 'pix' | 'boleto') => void
  onSubmitCard: (card: CreditCardInfo, holder: CreditCardHolderInfo) => Promise<CardSubmitOutcome>
  onBack: () => void
  /** Feature 034: cartão salvo da conta (só para o dono); nulo sem cartão. */
  savedCard: SavedCardInfo | null
  /** O cartão salvo está selecionado (o formulário não está montado). */
  usingSavedCard: boolean
  onUseOtherCard: () => void
  onUseSavedCard: () => void
  onPayWithSavedCard: () => void
  /** Caixa "Salvar este cartão…". */
  saveCard: boolean
  onSaveCardChange: (value: boolean) => void
}

/** Passo 3: "Forma de pagamento" (design/plan-wizard §5.3). */
const CheckoutMethodStep = ({
  kind,
  paymentsEnabled,
  available,
  activeMethod,
  onChoose,
  error,
  onRetry,
  blockedReason,
  amount,
  starting,
  cardBusy,
  payerCpfCnpj,
  onStartCharge,
  onSubmitCard,
  onBack,
  savedCard,
  usingSavedCard,
  onUseOtherCard,
  onUseSavedCard,
  onPayWithSavedCard,
  saveCard,
  onSaveCardChange,
}: CheckoutMethodStepProps) => {
  const busy = starting != null || cardBusy
  const enabled = paymentsEnabled && available.length > 0 && activeMethod != null
  const blocked = !enabled || blockedReason != null || amount == null
  const value = amount != null ? formatBrl(amount) : null
  const payLabel = (verb: string) => (value ? `${verb} ${value}` : verb)
  const savedMode = activeMethod === 'credit_card' && savedCard != null && usingSavedCard

  // Recusa do cartão salvo (ou cartão que sumiu): o formulário abre e o foco vai para o número.
  useEffect(() => {
    if (!error?.focusCardNumber) return
    const frame = requestAnimationFrame(() => document.getElementById(CARD_NUMBER_ID)?.focus())
    return () => cancelAnimationFrame(frame)
  }, [error])

  const primary = (() => {
    if (savedMode && savedCard) {
      return (
        <Button
          variant="primary"
          size="lg"
          icon="lock"
          onClick={onPayWithSavedCard}
          loading={cardBusy}
          disabled={blocked || starting != null}
        >
          {/* Texto longo no celular: pode ir para duas linhas (o botão continua com 44 px de altura mínima). */}
          <span className="whitespace-normal text-center">
            {payLabel('Pagar')} com <SavedCardLabel card={savedCard} />
          </span>
        </Button>
      )
    }
    if (activeMethod === 'credit_card') {
      return (
        <Button type="submit" form={CARD_FORM_ID} variant="primary" size="lg" icon="lock" loading={cardBusy} disabled={blocked || starting != null}>
          {payLabel('Pagar')}
        </Button>
      )
    }
    const charge: 'pix' | 'boleto' = activeMethod === 'boleto' ? 'boleto' : 'pix'
    return (
      <Button
        variant="primary"
        size="lg"
        icon={charge === 'pix' ? 'qr' : 'file'}
        onClick={() => onStartCharge(charge)}
        loading={starting === charge}
        disabled={blocked || busy}
      >
        {payLabel(charge === 'pix' ? 'Gerar PIX de' : 'Gerar boleto de')}
      </Button>
    )
  })()

  // Nota do topo e formulário: só sem cartão salvo ou em "Usar outro cartão" (desmonta ao sair do passo
  // ou ao voltar para o cartão salvo, e os campos somem junto).
  const cardForm = (
    <>
      <p className="m-0 mb-3.5 flex gap-2 text-[12.5px] text-ink-2">
        <AdminIcon name="shield" className="mt-0.5 h-4 w-4 text-ok" />
        <span>Os dados do cartão são enviados com segurança para o processamento e não ficam guardados no AvaBot.</span>
      </p>
      <CreditCardForm
        idPrefix={CARD_ID_PREFIX}
        formId={CARD_FORM_ID}
        hideSubmit
        defaultHolder={payerCpfCnpj ? { cpfCnpj: payerCpfCnpj } : undefined}
        onSubmit={onSubmitCard}
        disabled={blocked || starting != null}
        showSaveOption
        saveCard={saveCard}
        onSaveCardChange={onSaveCardChange}
        replacesCard={savedCard}
      />
    </>
  )

  return (
    <Card as="section" aria-labelledby={CHECKOUT_STEP_TITLE_ID}>
      <CardHeader
        titleId={CHECKOUT_STEP_TITLE_ID}
        titleFocusable
        icon="card"
        title="Forma de pagamento"
        subtitle="Escolha como pagar. Tudo acontece aqui no painel."
      />

      {!enabled ? (
        <Alert tone="warn">{PAYMENT_UNAVAILABLE_MESSAGE}</Alert>
      ) : (
        <>
          <PaymentMethodPicker value={activeMethod} available={available} onChange={onChoose} kind={kind} disabled={busy} />

          {(error || blockedReason) && (
            <div className="mt-3.5 flex flex-col gap-2.5">
              {blockedReason && <Alert tone="warn">{blockedReason}</Alert>}
              {error && (
                <Alert
                  tone="err"
                  live
                  action={
                    error.retry ? (
                      <Button size="sm" onClick={onRetry} disabled={busy}>
                        Tentar de novo
                      </Button>
                    ) : undefined
                  }
                >
                  {error.message}
                </Alert>
              )}
            </div>
          )}

          {activeMethod && (
            <div role="group" aria-labelledby={methodTitleId(activeMethod)} className="mt-4 border-t border-gray-100 pt-4">
              {activeMethod === 'pix' && (
                <p className="m-0 text-[13px] text-ink-2">
                  O QR Code e o código "copia e cola" aparecem em seguida. A confirmação costuma levar poucos segundos.
                </p>
              )}
              {activeMethod === 'boleto' && (
                <p className="m-0 text-[13px] text-ink-2">
                  A linha digitável e o PDF aparecem em seguida. A compensação leva até 3 dias úteis.
                </p>
              )}
              {activeMethod === 'credit_card' &&
                (savedCard ? (
                  <SavedCardOption
                    card={savedCard}
                    mode={usingSavedCard ? 'saved' : 'other'}
                    onUseOther={onUseOtherCard}
                    onUseSaved={onUseSavedCard}
                    disabled={busy}
                    controlsId={CARD_REGION_ID}
                    numberFieldId={CARD_NUMBER_ID}
                  >
                    {cardForm}
                  </SavedCardOption>
                ) : (
                  cardForm
                ))}
            </div>
          )}
        </>
      )}

      <CardFooter>
        <Button variant="ghost" icon="back" onClick={onBack} disabled={busy} className="mr-auto max-md:mr-0">
          Voltar
        </Button>
        {primary}
      </CardFooter>
    </Card>
  )
}

export default CheckoutMethodStep
