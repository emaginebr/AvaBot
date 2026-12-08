import Button from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import CpfCnpjField from '../CpfCnpjField'
import { CHECKOUT_STEP_TITLE_ID } from './checkoutParams'

interface CheckoutPayerStepProps {
  /** Só dígitos (fica no estado do checkout, nunca na URL). */
  value: string
  onChange: (digits: string) => void
  error?: string
  saving: boolean
  onSubmit: () => void
  onBack: () => void
}

/** Passo 2: "Dados do pagador" (design/plan-wizard §5.2). Sem autoFocus: o foco vai para o título. */
const CheckoutPayerStep = ({ value, onChange, error, saving, onSubmit, onBack }: CheckoutPayerStepProps) => (
  <Card
    as="form"
    aria-labelledby={CHECKOUT_STEP_TITLE_ID}
    noValidate
    onSubmit={(event) => {
      event.preventDefault()
      onSubmit()
    }}
  >
    <CardHeader titleId={CHECKOUT_STEP_TITLE_ID} titleFocusable icon="user" title="Dados do pagador" />

    <div className="flex flex-col gap-3.5">
      <p className="m-0 text-[13px] text-ink-2">
        Para emitir a cobrança, informe o CPF ou CNPJ de quem paga. Ele fica guardado na sua conta para os próximos pagamentos.
      </p>
      <div className="max-w-[320px]">
        <CpfCnpjField id="checkout-cpf-cnpj" value={value} onChange={onChange} error={error} disabled={saving} />
      </div>
    </div>

    <CardFooter>
      <Button variant="ghost" icon="back" onClick={onBack} disabled={saving} className="mr-auto max-md:mr-0">
        Voltar
      </Button>
      <Button type="submit" variant="primary" size="lg" loading={saving}>
        Continuar
      </Button>
    </CardFooter>
  </Card>
)

export default CheckoutPayerStep
