import type { PlanFeature } from '../../../../types/plan'
import { DEFAULT_AGENT_NAME, PLAN_FEATURE_LABELS } from '../../../../types/plan'
import AdminIcon from '../../AdminIcon'
import PlanChangeOutcome from '../../plans/PlanChangeOutcome'
import { PLAN_TOKENS_LABEL, formatFeatureList, formatTokenAmount, planChangeDate } from '../../plans/planFormat'
import type { PlanChangeContext } from '../../plans/planFormat'
import Alert from '../../ui/Alert'
import Button from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import { CHECKOUT_STEP_TITLE_ID } from './checkoutParams'

interface CheckoutConfirmStepProps {
  context: PlanChangeContext
  lost: PlanFeature[]
  /** Tokens do plano atual a cada 30 dias (null sem dados do plano). */
  fromTokens: number | null
  sending: boolean
  /** Erro do envio (mensagem da API ou o texto padrão). */
  error: string | null
  onBack: () => void
  onConfirm: () => void
}

const OUTCOME_TITLE_ID = 'checkout-confirmar-tipo-titulo'
const TOKENS_TEXT = 'Os tokens restantes do plano atual expiram na troca.'

const formatTokens = (tokens: number | null) => (tokens == null ? '—' : tokens > 0 ? formatTokenAmount(tokens) : 'Nenhum')

/**
 * Feature 035: passo 2 de 2 dos casos sem cobrança agora (downgrade, troca para mensal e cancelamento,
 * design/spec.md §5). Mostra o caso, as perdas e os tokens, e agenda a troca (ou cancela o plano) sem
 * pagamento.
 */
const CheckoutConfirmStep = ({ context, lost, fromTokens, sending, error, onBack, onConfirm }: CheckoutConfirmStepProps) => {
  const isCancel = context.preview.changeKind === 'cancel'
  const date = planChangeDate(context)

  return (
    <Card as="section" aria-labelledby={CHECKOUT_STEP_TITLE_ID}>
      <CardHeader
        titleId={CHECKOUT_STEP_TITLE_ID}
        titleFocusable
        icon={isCancel ? 'alert' : 'clock'}
        title={isCancel ? 'Cancelar plano' : 'Confirmar troca'}
        subtitle={
          isCancel ? 'Nada é cobrado agora. Confira o que será desligado.' : 'Nada é cobrado agora. Confira antes de agendar.'
        }
      />

      <div className="flex flex-col gap-3.5">
        <PlanChangeOutcome context={context} titleId={OUTCOME_TITLE_ID} />

        {isCancel ? (
          <>
            {lost.length > 0 && (
              <div className="rounded-xl border border-err-line bg-err-bg px-3.5 py-3 text-[13px]">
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
            <p className="m-0 flex gap-2 text-[12.5px] text-[#8a1a12]">
              <AdminIcon name="alert" className="mt-0.5 h-4 w-4" />
              <span>O agente passará a se chamar {DEFAULT_AGENT_NAME}, com a imagem padrão.</span>
            </p>
          </>
        ) : lost.length > 0 ? (
          <div className="flex items-start gap-2.5 rounded-xl border border-err-line bg-err-bg px-3.5 py-3 text-[13px] text-[#8a1a12]">
            <AdminIcon name="alert" className="mt-px h-[18px] w-[18px]" />
            <p className="m-0 min-w-0 flex-1">
              <b className="font-semibold">Você vai perder:</b> {formatFeatureList(lost)}. {TOKENS_TEXT}
            </p>
          </div>
        ) : (
          <Alert tone="warn">{TOKENS_TEXT}</Alert>
        )}

        {!isCancel && (
          <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-3.5 gap-y-1.5 rounded-xl border border-gray-200 px-3.5 py-2.5">
            <dt className="text-[12.5px] text-ink-3">{PLAN_TOKENS_LABEL}</dt>
            <dd className="m-0 text-[13px] font-medium text-ink">
              {formatTokens(fromTokens)} <span aria-hidden="true">→</span>
              <span className="sr-only"> para </span> {formatTokens(context.preview.newMonthlyTokens)}
            </dd>
            <dt className="text-[12.5px] text-ink-3">Tokens comprados</dt>
            <dd className="m-0 text-[13px] font-medium text-ink">Continuam até a própria validade.</dd>
          </dl>
        )}

        {error && (
          <Alert tone="err" live>
            {error}
          </Alert>
        )}
      </div>

      <CardFooter>
        <Button variant="ghost" onClick={onBack} disabled={sending} className="mr-auto max-md:mr-0">
          Voltar
        </Button>
        <Button variant={isCancel ? 'danger' : 'primary'} size="lg" onClick={onConfirm} loading={sending}>
          {isCancel ? 'Cancelar plano' : date ? `Agendar troca para ${date}` : 'Agendar troca'}
        </Button>
      </CardFooter>
    </Card>
  )
}

export default CheckoutConfirmStep
