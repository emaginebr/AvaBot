import { useState } from 'react'
import type { ReactNode } from 'react'
import type { CheckoutState } from '../../../../hooks/useCheckout'
import { REFUSED_MESSAGE } from '../../../../hooks/useCheckout'
import type { PaymentCheckoutInfo } from '../../../../types/payment'
import { PAYMENT_METHOD_LABELS } from '../../../../types/payment'
import AdminIcon from '../../AdminIcon'
import type { AdminIconName } from '../../AdminIcon'
import { PAYMENT_BADGES } from '../../plans/purchaseFormat'
import Alert from '../../ui/Alert'
import Button, { ButtonLink } from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import InlineConfirm from '../../ui/InlineConfirm'
import KeyValueList from '../../ui/KeyValueList'
import type { KeyValueItem } from '../../ui/KeyValueList'
import { ErrorState, LoadingState } from '../../ui/States'
import StatusBadge from '../../ui/StatusBadge'
import BoletoPanel from '../BoletoPanel'
import PixPanel from '../PixPanel'
import { cardBrandName, formatBrl } from '../paymentFormat'
import { CHECKOUT_STEP_TITLE_ID } from './checkoutParams'

interface CheckoutPaymentStepProps {
  checkout: CheckoutState
  /** Dono do agente: cancela e gera pagamento novo. Membros só acompanham. */
  isOwner: boolean
  /** Dá para começar de novo (o tipo da compra é conhecido). */
  canRestart: boolean
  /** Volta ao passo 3 sem a compra ("Pagar de novo", "Começar de novo"). */
  onRestart: () => void
  /** Botão final e "Pagar depois" (destino da `origem`). */
  done: { to: string; label: string }
  /** "Ver histórico de compras". */
  historyTo: string
  /** "O agente agora está no plano Business." / "5.000.000 tokens adicionados ao saldo avulso." */
  paidMessage: string
  /** Detalhes da assinatura paga (plano, próxima cobrança, forma). */
  paidDetails?: KeyValueItem[] | null
  /** `acao=cancelar`: abre a confirmação de cancelamento já expandida. */
  initialCancelOpen: boolean
  /**
   * Feature 036: chamado ao clicar no botão final ou em "Pagar depois" (antes de navegar), com a
   * situação do pagamento. Só interface: não muda a lógica do pagamento.
   */
  onDone?: (status: PaymentCheckoutInfo['status'] | null) => void
  /** Feature 036: rótulo de "Pagar depois" (o wizard do primeiro agente usa "Ir para o painel"). */
  laterLabel?: string
}

interface HeaderInfo {
  icon?: AdminIconName
  iconTone?: 'ava' | 'ok' | 'warn' | 'danger'
  title: string
  subtitle?: string
}

const CANCEL_ID = 'checkout-cancelar-pagamento'
const CANCEL_OPENER_ID = 'checkout-cancelar-pagamento-botao'

const headerOf = (checkout: PaymentCheckoutInfo | null): HeaderInfo => {
  if (!checkout) return { title: 'Pagamento' }
  switch (checkout.status) {
    case 'pending':
      if (checkout.method === 'pix') {
        return { icon: 'qr', title: 'Pague com PIX', subtitle: 'Abra o app do banco e leia o QR Code, ou copie o código.' }
      }
      if (checkout.method === 'boleto') {
        return { icon: 'file', title: 'Pague o boleto', subtitle: 'Pague pela linha digitável ou pelo PDF.' }
      }
      return { icon: 'card', title: 'Processando o pagamento', subtitle: 'Pagamento em processamento. Esta tela atualiza sozinha.' }
    case 'paid':
      return { icon: 'check', iconTone: 'ok', title: 'Pagamento confirmado' }
    case 'expired':
      return { icon: 'clock', iconTone: 'warn', title: checkout.method === 'boleto' ? 'Boleto vencido' : 'PIX expirado' }
    case 'canceled':
      return { icon: 'x', title: 'Pagamento cancelado' }
    case 'refused':
      return { icon: 'x', iconTone: 'danger', title: 'Pagamento recusado' }
    case 'refunded':
      return { icon: 'back', iconTone: 'danger', title: 'Pagamento estornado' }
    case 'review':
      return { icon: 'eye', iconTone: 'warn', title: 'Pagamento em revisão' }
    default:
      return { title: 'Pagamento' }
  }
}

const HOW_TO_PAY = [
  'Abra o app do seu banco e escolha pagar com PIX.',
  'Leia o QR Code ou cole o código copiado.',
  'Confirme o valor. Esta tela muda sozinha quando o pagamento for confirmado.',
]

/** Passo 4: "Pagamento" e "Concluído" (design/plan-wizard §5.4 e §5.5). */
const CheckoutPaymentStep = ({
  checkout: state,
  isOwner,
  canRestart,
  onRestart,
  done,
  historyTo,
  paidMessage,
  paidDetails,
  initialCancelOpen,
  onDone,
  laterLabel = 'Pagar depois',
}: CheckoutPaymentStepProps) => {
  const { status, checkout, fresh, notice, canceling, starting } = state
  const [cancelOpen, setCancelOpen] = useState(initialCancelOpen)
  const header = headerOf(checkout)
  const badge = checkout ? PAYMENT_BADGES[checkout.status] : null
  const pending = checkout?.status === 'pending'
  const cancelable = pending && isOwner && (checkout?.method === 'pix' || checkout?.method === 'boleto')
  const showCancel = cancelable && cancelOpen
  const handleDone = onDone ? () => onDone(checkout?.status ?? null) : undefined

  const backButton = (variant: 'primary' | 'secondary' = 'secondary') => (
    <ButtonLink to={done.to} variant={variant} onClick={handleDone}>
      {done.label}
    </ButtonLink>
  )

  const autoUpdate = status.timedOut ? (
    <Alert
      tone="warn"
      action={
        <Button size="sm" icon="refresh" onClick={status.refresh}>
          Atualizar
        </Button>
      }
    >
      A atualização automática parou. Se já pagou, atualize para ver a confirmação.
    </Alert>
  ) : status.error ? (
    <p className="m-0 text-[12px] text-ink-3">Não foi possível atualizar agora. Tentando de novo…</p>
  ) : (
    <p className="m-0 flex items-center gap-2 text-[12px] text-ink-3">
      <span aria-hidden="true" className="h-2 w-2 animate-blink rounded-full bg-ava-500 motion-reduce:animate-none" />
      Atualizando automaticamente…
    </p>
  )

  const restartButton = (label: string) => (
    <Button variant="primary" onClick={onRestart}>
      {label}
    </Button>
  )

  let body: ReactNode = null
  let footer: ReactNode = null

  if (!checkout) {
    body = status.error ? (
      <ErrorState title="Não foi possível consultar o pagamento." description={status.error} onRetry={status.refresh} />
    ) : (
      <LoadingState rows={0} label="Consultando o pagamento…" />
    )
    footer = backButton()
  } else {
    switch (checkout.status) {
      case 'paid':
        body = (
          <>
            <div role="status" className="flex flex-col items-center gap-2.5 py-4 text-center">
              <span aria-hidden="true" className="grid h-14 w-14 place-items-center rounded-full bg-ok-bg text-ok">
                <AdminIcon name="check" className="h-7 w-7" />
              </span>
              <p className="m-0 text-[13.5px] text-ink-2">{paidMessage}</p>
              <p className="m-0 text-[12.5px] text-ink-3">
                {formatBrl(checkout.amount, checkout.currency)}
                {checkout.card?.last4
                  ? ` · ${cardBrandName(checkout.card.brand)} final ${checkout.card.last4}`
                  : checkout.method
                    ? ` · ${PAYMENT_METHOD_LABELS[checkout.method]}`
                    : ''}
              </p>
            </div>
            {paidDetails && paidDetails.length > 0 && <KeyValueList items={paidDetails} className="mt-2" />}
          </>
        )
        footer = (
          <>
            <ButtonLink to={historyTo} className="mr-auto max-md:mr-0">
              Ver histórico de compras
            </ButtonLink>
            {backButton('primary')}
          </>
        )
        break
      case 'pending':
        body = (
          <>
            {checkout.method === 'pix' && checkout.pix ? (
              <>
                <PixPanel pix={checkout.pix} amount={checkout.amount} currency={checkout.currency} layout="split" />
                <div className="mt-5 border-t border-gray-100 pt-4">
                  <h3 className="m-0 text-sm font-semibold text-ink">Como pagar</h3>
                  <ol className="m-0 mt-2.5 flex list-none flex-col gap-2 p-0 text-[13px] text-ink-2">
                    {HOW_TO_PAY.map((text, index) => (
                      <li key={text} className="flex items-start gap-2.5">
                        <span
                          aria-hidden="true"
                          className="grid h-[22px] w-[22px] flex-none place-items-center rounded-full bg-ava-50 text-[11.5px] font-semibold text-ava-700"
                        >
                          {index + 1}
                        </span>
                        {text}
                      </li>
                    ))}
                  </ol>
                  <div className="mt-3.5">{autoUpdate}</div>
                </div>
              </>
            ) : checkout.method === 'boleto' && checkout.boleto ? (
              <>
                <BoletoPanel purchaseId={checkout.purchaseId} boleto={checkout.boleto} amount={checkout.amount} currency={checkout.currency} />
                <div className="mt-4">{autoUpdate}</div>
              </>
            ) : (
              <>
                <Alert tone="info" icon="clock" live>
                  Pagamento em processamento. Esta tela atualiza sozinha.
                </Alert>
                <div className="mt-4">{autoUpdate}</div>
              </>
            )}
          </>
        )
        footer = (
          <>
            {cancelable && (
              <Button
                id={CANCEL_OPENER_ID}
                variant="dangerGhost"
                onClick={() => setCancelOpen(true)}
                aria-expanded={false}
                aria-controls={CANCEL_ID}
                className="mr-auto max-md:mr-0"
              >
                Cancelar pagamento
              </Button>
            )}
            <ButtonLink to={done.to} onClick={handleDone}>
              {laterLabel}
            </ButtonLink>
          </>
        )
        break
      case 'expired': {
        const charge = checkout.method === 'boleto' ? 'boleto' : 'pix'
        body = (
          <Alert tone="warn" live>
            {checkout.method === 'boleto' ? 'Este boleto venceu. Gere um novo.' : 'Este PIX expirou. Gere um novo.'}
          </Alert>
        )
        footer = (
          <>
            {backButton()}
            {isOwner && fresh && (checkout.method === 'pix' || checkout.method === 'boleto') ? (
              <Button variant="primary" icon="refresh" onClick={() => void state.startCharge(charge)} loading={starting != null}>
                {charge === 'pix' ? 'Gerar novo PIX' : 'Gerar novo boleto'}
              </Button>
            ) : isOwner && canRestart ? (
              restartButton('Começar de novo')
            ) : null}
          </>
        )
        break
      }
      case 'canceled':
        body = (
          <Alert tone="info" live>
            Pagamento cancelado. Nada foi cobrado.
          </Alert>
        )
        footer = (
          <>
            {backButton()}
            {isOwner && fresh ? restartButton('Pagar de novo') : isOwner && canRestart ? restartButton('Começar de novo') : null}
          </>
        )
        break
      case 'refused':
        body = (
          <Alert tone="err" live>
            {REFUSED_MESSAGE}
          </Alert>
        )
        footer = (
          <>
            {backButton()}
            {isOwner && canRestart ? restartButton('Começar de novo') : null}
          </>
        )
        break
      case 'refunded':
        body = (
          <Alert tone="warn" live>
            Pagamento estornado. O que foi liberado por ele foi revertido.
          </Alert>
        )
        footer = backButton()
        break
      case 'review':
        body = (
          <Alert tone="warn" live>
            Pagamento em revisão: o valor recebido não confere com a cobrança. A liberação fica suspensa até a conferência.
          </Alert>
        )
        footer = backButton()
        break
      default:
        footer = backButton()
    }
  }

  const handleCancel = async () => {
    const ok = await state.cancelPayment()
    if (ok) setCancelOpen(false)
  }

  return (
    <Card as="section" aria-labelledby={CHECKOUT_STEP_TITLE_ID}>
      <CardHeader
        titleId={CHECKOUT_STEP_TITLE_ID}
        titleFocusable
        icon={header.icon}
        iconTone={header.iconTone}
        title={header.title}
        subtitle={header.subtitle}
        actions={
          badge ? <StatusBadge tone={badge.tone} icon={badge.icon} label={badge.label} pulse={pending} /> : undefined
        }
      />

      <div className="flex flex-col">
        {notice && (
          <Alert tone="info" live className="mb-4">
            {notice}
          </Alert>
        )}
        {body}
      </div>

      {showCancel ? (
        <InlineConfirm
          id={CANCEL_ID}
          className="mt-5"
          title="Cancelar este pagamento?"
          icon="alert"
          tone="danger"
          confirmLabel="Cancelar pagamento"
          cancelLabel="Voltar"
          loading={canceling}
          onConfirm={() => void handleCancel()}
          onCancel={() => setCancelOpen(false)}
          returnFocusId={CANCEL_OPENER_ID}
        >
          {checkout?.method === 'boleto'
            ? 'O boleto deixa de valer e a compra fica como cancelada. Se já pagou, não cancele: a compensação leva até 3 dias úteis.'
            : 'O PIX deixa de valer e a compra fica como cancelada. Se já pagou, aguarde a confirmação.'}
        </InlineConfirm>
      ) : (
        footer && <CardFooter>{footer}</CardFooter>
      )}
    </Card>
  )
}

export default CheckoutPaymentStep
