import type { ReactNode } from 'react'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import { formatCpfCnpj, onlyDigits } from './paymentFormat'

interface CpfCnpjFieldProps {
  id: string
  /** Só dígitos. */
  value: string
  onChange: (digits: string) => void
  label?: ReactNode
  hint?: ReactNode
  error?: ReactNode
  required?: boolean
  disabled?: boolean
  autoFocus?: boolean
}

/**
 * Campo "CPF ou CNPJ" com máscara progressiva (CPF até 11 dígitos, CNPJ depois). A validação
 * (dígitos verificadores) fica com quem envia, por `isValidCpfCnpj`.
 */
const CpfCnpjField = ({
  id,
  value,
  onChange,
  label = 'CPF ou CNPJ',
  hint,
  error,
  required = true,
  disabled,
  autoFocus,
}: CpfCnpjFieldProps) => (
  <Field id={id} label={label} hint={hint} error={error} required={required}>
    <Input
      type="text"
      inputMode="numeric"
      autoComplete="off"
      placeholder="000.000.000-00"
      maxLength={18}
      mono
      value={formatCpfCnpj(value)}
      onChange={(event) => onChange(onlyDigits(event.target.value).slice(0, 14))}
      disabled={disabled}
      required={required}
      autoFocus={autoFocus}
      data-autofocus={autoFocus || undefined}
    />
  </Field>
)

export default CpfCnpjField
