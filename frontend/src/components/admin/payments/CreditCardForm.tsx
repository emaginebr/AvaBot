import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { useAuthStore } from '../../../stores/useAuthStore'
import type { CreditCardHolderInfo, CreditCardInfo } from '../../../types/payment'
import AdminIcon from '../AdminIcon'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import Checkbox from '../ui/Checkbox'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import { cx } from '../ui/cx'
import CpfCnpjField from './CpfCnpjField'
import SavedCardLabel from './SavedCardLabel'
import {
  CARD_BRAND_LABELS,
  detectCardBrand,
  formatCardNumber,
  formatCep,
  formatExpiry,
  formatPhone,
  isExpiryPast,
  isValidCardNumber,
  isValidCpfCnpj,
  isValidEmail,
  onlyDigits,
  parseExpiry,
} from './paymentFormat'

/** Resultado do envio, para o formulário saber o que limpar. */
export type CardSubmitOutcome = 'success' | 'refused' | 'failed'

export interface CardHolderDefaults {
  name?: string
  email?: string
  /** Só dígitos. */
  cpfCnpj?: string
}

interface CreditCardFormProps {
  /** Prefixo dos ids dos campos (único na tela). */
  idPrefix: string
  /** "Pagar R$ 24,75" ou "Salvar cartão" (ignorado com `hideSubmit`). */
  submitLabel?: string
  /** id do `<form>`, para um botão de envio fora dele (`form="…"`, rodapé do checkout). */
  formId?: string
  /**
   * Sem o botão interno nem a nota de segurança do rodapé: quem usa põe o envio no próprio rodapé
   * (`type="submit" form={formId}`) e a nota acima dos campos.
   */
  hideSubmit?: boolean
  /** Titular: sem isso, vem o nome e o email da conta. */
  defaultHolder?: CardHolderDefaults
  /**
   * Envia o cartão. Os objetos só existem durante a chamada: quem recebe não deve guardá-los em
   * estado, store, storage nem logá-los.
   */
  onSubmit: (card: CreditCardInfo, holder: CreditCardHolderInfo) => Promise<CardSubmitOutcome>
  /** Trava o formulário (ex.: outra ação do diálogo em andamento). */
  disabled?: boolean
  /** Feature 034: mostra a caixa "Salvar este cartão…" com a nota de segurança. */
  showSaveOption?: boolean
  /** Caixa "Salvar" controlada por quem usa (vai na requisição; a recusa a desmarca). */
  saveCard?: boolean
  onSaveCardChange?: (value: boolean) => void
  /** Cartão já salvo: com a caixa marcada, aparece o aviso de substituição. */
  replacesCard?: { brand: string | null; last4: string } | null
}

type FieldKey =
  | 'number'
  | 'printedName'
  | 'expiry'
  | 'ccv'
  | 'holderName'
  | 'holderEmail'
  | 'holderCpfCnpj'
  | 'postalCode'
  | 'addressNumber'
  | 'phone'

type FieldErrors = Partial<Record<FieldKey, string>>

/** Ordem de foco no primeiro erro. */
const FIELD_ORDER: FieldKey[] = [
  'number',
  'printedName',
  'expiry',
  'ccv',
  'holderName',
  'holderEmail',
  'holderCpfCnpj',
  'postalCode',
  'addressNumber',
  'phone',
]

/**
 * Formulário do cartão de crédito no próprio painel (contracts/ui.md, item 3; research R4).
 *
 * Privacidade: todos os dados ficam só no estado local deste componente (useState). Nada vai para
 * store, localStorage, sessionStorage, cookie ou console; o estado some ao desmontar, o número e o
 * CVV são apagados depois de qualquer envio e todo o cartão depois de um envio aprovado.
 */
const CreditCardForm = ({
  idPrefix,
  submitLabel = 'Pagar',
  formId,
  hideSubmit = false,
  defaultHolder,
  onSubmit,
  disabled = false,
  showSaveOption = false,
  saveCard = false,
  onSaveCardChange,
  replacesCard = null,
}: CreditCardFormProps) => {
  const user = useAuthStore((state) => state.user)
  const [number, setNumber] = useState('')
  const [printedName, setPrintedName] = useState('')
  const [expiry, setExpiry] = useState('')
  const [ccv, setCcv] = useState('')
  const [holderName, setHolderName] = useState(() => defaultHolder?.name ?? user?.name ?? '')
  const [holderEmail, setHolderEmail] = useState(() => defaultHolder?.email ?? user?.email ?? '')
  const [holderCpfCnpj, setHolderCpfCnpj] = useState(() => defaultHolder?.cpfCnpj ?? '')
  const [postalCode, setPostalCode] = useState('')
  const [addressNumber, setAddressNumber] = useState('')
  const [phone, setPhone] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [submitting, setSubmitting] = useState(false)
  // Trava síncrona contra duplo envio (o estado só muda no próximo render).
  const submittingRef = useRef(false)
  const formRef = useRef<HTMLFormElement>(null)

  const id = (key: FieldKey) => `${idPrefix}-${key}`
  const numberDigits = onlyDigits(number)
  const brand = detectCardBrand(numberDigits)
  const ccvLength = brand === 'amex' ? 4 : 3

  const clearError = (key: FieldKey) => setErrors((prev) => (prev[key] ? { ...prev, [key]: undefined } : prev))

  const validate = (): FieldErrors => {
    const next: FieldErrors = {}
    if (!isValidCardNumber(numberDigits)) next.number = 'Número do cartão inválido.'
    if (!printedName.trim()) next.printedName = 'Informe o nome impresso no cartão.'
    const parsed = parseExpiry(expiry)
    if (!parsed) next.expiry = 'Informe a validade no formato MM/AA.'
    else if (isExpiryPast(parsed.month, parsed.year)) next.expiry = 'Validade do cartão vencida.'
    const ccvDigits = onlyDigits(ccv)
    if (brand ? ccvDigits.length !== ccvLength : ccvDigits.length < 3 || ccvDigits.length > 4) next.ccv = 'CVV inválido.'
    if (!holderName.trim()) next.holderName = 'Informe o nome do titular.'
    if (!isValidEmail(holderEmail)) next.holderEmail = 'Informe um email válido.'
    if (!isValidCpfCnpj(holderCpfCnpj)) next.holderCpfCnpj = 'Informe um CPF ou CNPJ válido.'
    if (onlyDigits(postalCode).length !== 8) next.postalCode = 'Informe o CEP com 8 dígitos.'
    if (!addressNumber.trim()) next.addressNumber = 'Informe o número do endereço.'
    const phoneDigits = onlyDigits(phone)
    if (phoneDigits.length < 10 || phoneDigits.length > 11) next.phone = 'Informe o telefone com DDD.'
    return next
  }

  const focusField = (key: FieldKey) => {
    formRef.current?.querySelector<HTMLInputElement>(`#${CSS.escape(id(key))}`)?.focus()
  }

  const clearCard = (all: boolean) => {
    setNumber('')
    setCcv('')
    if (all) {
      setPrintedName('')
      setExpiry('')
    }
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    // O evento sintético sobe pela árvore React: sem isto, um <form> em volta também receberia o
    // submit.
    event.stopPropagation()
    if (submittingRef.current || disabled) return

    const found = validate()
    setErrors(found)
    const first = FIELD_ORDER.find((key) => found[key])
    if (first) {
      focusField(first)
      return
    }

    const parsed = parseExpiry(expiry)
    if (!parsed) return

    submittingRef.current = true
    setSubmitting(true)
    let outcome: CardSubmitOutcome = 'failed'
    try {
      outcome = await onSubmit(
        {
          holderName: printedName.trim(),
          number: numberDigits,
          expiryMonth: parsed.month,
          expiryYear: parsed.year,
          ccv: onlyDigits(ccv),
        },
        {
          name: holderName.trim(),
          email: holderEmail.trim(),
          cpfCnpj: onlyDigits(holderCpfCnpj),
          postalCode: onlyDigits(postalCode),
          addressNumber: addressNumber.trim(),
          phone: onlyDigits(phone),
        },
      )
    } catch {
      // Sem log: o erro poderia carregar dados do envio.
      outcome = 'failed'
    } finally {
      // Depois de qualquer envio, número e CVV saem da tela; aprovado, sai o cartão inteiro.
      clearCard(outcome === 'success')
      submittingRef.current = false
      setSubmitting(false)
    }
    if (outcome !== 'success') focusField('number')
  }

  const locked = disabled || submitting
  const showReplaceWarning = showSaveOption && saveCard && replacesCard != null

  return (
    <form
      ref={formRef}
      id={formId}
      onSubmit={handleSubmit}
      noValidate
      autoComplete="on"
      className={cx('flex flex-col gap-3.5', hideSubmit && 'max-w-[620px]')}
    >
      <Field
        id={id('number')}
        label="Número do cartão"
        required
        error={errors.number}
        labelAside={
          brand ? (
            <span className="rounded-md bg-ava-50 px-2 py-0.5 text-xs font-semibold text-ava-700" aria-live="polite">
              {CARD_BRAND_LABELS[brand]}
            </span>
          ) : null
        }
      >
        <Input
          type="text"
          inputMode="numeric"
          autoComplete="cc-number"
          placeholder="0000 0000 0000 0000"
          maxLength={23}
          mono
          value={formatCardNumber(number)}
          onChange={(event) => {
            setNumber(onlyDigits(event.target.value).slice(0, 19))
            clearError('number')
          }}
          disabled={locked}
          required
          data-autofocus
        />
      </Field>

      <Field id={id('printedName')} label="Nome impresso no cartão" required error={errors.printedName}>
        <Input
          type="text"
          autoComplete="cc-name"
          autoCapitalize="characters"
          value={printedName}
          onChange={(event) => {
            setPrintedName(event.target.value.toUpperCase())
            clearError('printedName')
          }}
          disabled={locked}
          required
        />
      </Field>

      <div className="grid grid-cols-2 gap-3">
        <Field id={id('expiry')} label="Validade" required error={errors.expiry}>
          <Input
            type="text"
            inputMode="numeric"
            autoComplete="cc-exp"
            placeholder="MM/AA"
            maxLength={5}
            mono
            value={formatExpiry(expiry)}
            onChange={(event) => {
              setExpiry(onlyDigits(event.target.value).slice(0, 4))
              clearError('expiry')
            }}
            disabled={locked}
            required
          />
        </Field>
        <Field id={id('ccv')} label="CVV" required error={errors.ccv}>
          <Input
            type="password"
            inputMode="numeric"
            autoComplete="cc-csc"
            placeholder={brand === 'amex' ? '0000' : '000'}
            maxLength={4}
            mono
            value={ccv}
            onChange={(event) => {
              setCcv(onlyDigits(event.target.value).slice(0, 4))
              clearError('ccv')
            }}
            disabled={locked}
            required
          />
        </Field>
      </div>

      <fieldset className="m-0 flex min-w-0 flex-col gap-3.5 border-0 border-t border-gray-100 p-0 pt-3.5">
        <legend className="float-left mb-1 w-full p-0 text-[13.5px] font-semibold text-ink">Dados do titular</legend>

        <Field id={id('holderName')} label="Nome" required error={errors.holderName}>
          <Input
            type="text"
            autoComplete="name"
            value={holderName}
            onChange={(event) => {
              setHolderName(event.target.value)
              clearError('holderName')
            }}
            disabled={locked}
            required
          />
        </Field>

        <Field id={id('holderEmail')} label="Email" required error={errors.holderEmail}>
          <Input
            type="email"
            autoComplete="email"
            value={holderEmail}
            onChange={(event) => {
              setHolderEmail(event.target.value)
              clearError('holderEmail')
            }}
            disabled={locked}
            required
          />
        </Field>

        <CpfCnpjField
          id={id('holderCpfCnpj')}
          value={holderCpfCnpj}
          onChange={(digits) => {
            setHolderCpfCnpj(digits)
            clearError('holderCpfCnpj')
          }}
          error={errors.holderCpfCnpj}
          disabled={locked}
        />

        <div className="grid grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)] gap-3">
          <Field id={id('postalCode')} label="CEP" required error={errors.postalCode}>
            <Input
              type="text"
              inputMode="numeric"
              autoComplete="postal-code"
              placeholder="00000-000"
              maxLength={9}
              mono
              value={formatCep(postalCode)}
              onChange={(event) => {
                setPostalCode(onlyDigits(event.target.value).slice(0, 8))
                clearError('postalCode')
              }}
              disabled={locked}
              required
            />
          </Field>
          <Field id={id('addressNumber')} label="Número" required error={errors.addressNumber}>
            <Input
              type="text"
              autoComplete="off"
              maxLength={10}
              value={addressNumber}
              onChange={(event) => {
                setAddressNumber(event.target.value)
                clearError('addressNumber')
              }}
              disabled={locked}
              required
            />
          </Field>
        </div>

        <Field id={id('phone')} label="Telefone" required error={errors.phone}>
          <Input
            type="tel"
            inputMode="tel"
            autoComplete="tel-national"
            placeholder="(11) 99999-9999"
            maxLength={15}
            mono
            value={formatPhone(phone)}
            onChange={(event) => {
              setPhone(onlyDigits(event.target.value).slice(0, 11))
              clearError('phone')
            }}
            disabled={locked}
            required
          />
        </Field>
      </fieldset>

      {showSaveOption && (
        <div className="flex flex-col gap-2.5 border-t border-gray-100 pt-3.5">
          <Checkbox
            id={`${idPrefix}-salvar`}
            checked={saveCard}
            onChange={(event) => onSaveCardChange?.(event.target.checked)}
            disabled={locked}
            aria-describedby={cx(`${idPrefix}-salvar-nota`, showReplaceWarning && `${idPrefix}-salvar-aviso`)}
            label="Salvar este cartão para as próximas compras"
            className="has-disabled:cursor-not-allowed has-disabled:opacity-50"
          />
          <p id={`${idPrefix}-salvar-nota`} className="m-0 flex items-start gap-2 text-[12.5px] text-ink-3">
            <AdminIcon name="lock" className="mt-px h-3.5 w-3.5 flex-none text-ink-3" />
            <span>
              Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam no
              AvaBot.
            </span>
          </p>
          {showReplaceWarning && replacesCard && (
            <div id={`${idPrefix}-salvar-aviso`}>
              <Alert tone="warn" live>
                Este cartão vai substituir o <SavedCardLabel card={replacesCard} /> salvo.
              </Alert>
            </div>
          )}
        </div>
      )}

      {!hideSubmit && (
        <>
          <p className="m-0 flex items-start gap-2 rounded-xl bg-gray-50 px-3 py-2.5 text-[12.5px] text-ink-2">
            <AdminIcon name="lock" className="mt-px h-3.5 w-3.5 text-ink-3" />
            <span>Os dados do cartão são enviados com segurança para o processamento e não ficam guardados no AvaBot.</span>
          </p>

          <Button type="submit" variant="primary" size="lg" icon="card" loading={submitting} disabled={disabled}>
            {submitLabel}
          </Button>
        </>
      )}
    </form>
  )
}

export default CreditCardForm
