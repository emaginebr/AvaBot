import { useImperativeHandle, useRef } from 'react'
import type { ClipboardEvent, KeyboardEvent, Ref } from 'react'

export const CODE_LENGTH = 6

export type CodeInputStatus = 'idle' | 'error' | 'success' | 'disabled'

export interface CodeInputHandle {
  /** Foco na 1ª caixa com o conteúdo selecionado (digitar de novo substitui o código). */
  focusFirst: () => void
}

interface CodeInputProps {
  /** 0 a 6 dígitos. */
  value: string
  onChange: (value: string) => void
  /** Chamado quando o código chega a 6 dígitos (digitando, colando ou pelo preenchimento do sistema). */
  onComplete: (code: string) => void
  status: CodeInputStatus
  /** id do erro ou da dica. */
  describedBy?: string
  autoFocus?: boolean
  ref?: Ref<CodeInputHandle>
}

const digitsOnly = (value: string) => value.replace(/\D/g, '')

const boxClass = (status: CodeInputStatus, filled: boolean) => {
  const base =
    'h-14 w-full min-w-0 rounded-xl border text-center font-ui-mono text-2xl font-medium text-ink outline-none transition-colors motion-reduce:transition-none'
  if (status === 'success') return `${base} border-ok bg-ok-bg text-ok`
  if (status === 'error') return `${base} border-err bg-err-bg/40 focus:border-err focus:ring-4 focus:ring-err-bg`
  if (status === 'disabled') return `${base} border-gray-200 bg-gray-50 opacity-60`
  return `${base} ${filled ? 'border-ava-300 bg-ava-50/50' : 'border-gray-300 bg-white'} focus:border-ava-600 focus:ring-4 focus:ring-ava-100`
}

/**
 * Código de 6 dígitos em caixas separadas (feature 036, design/verify-email §CodeInput). Só aceita
 * números; colar distribui os dígitos a partir da 1ª caixa; `one-time-code` deixa o sistema sugerir o
 * código do e-mail. Envia sozinho ao completar.
 */
const CodeInput = ({ value, onChange, onComplete, status, describedBy, autoFocus = false, ref }: CodeInputProps) => {
  const inputs = useRef<(HTMLInputElement | null)[]>([])
  const disabled = status === 'disabled' || status === 'success'

  useImperativeHandle(ref, () => ({
    focusFirst: () => {
      const first = inputs.current[0]
      first?.focus()
      first?.select()
    },
  }))

  const focusAt = (index: number) => {
    const target = inputs.current[Math.max(0, Math.min(CODE_LENGTH - 1, index))]
    target?.focus()
    target?.select()
  }

  const commit = (next: string) => {
    const clean = digitsOnly(next).slice(0, CODE_LENGTH)
    onChange(clean)
    if (clean.length === CODE_LENGTH) onComplete(clean)
    return clean
  }

  /** Vários dígitos de uma vez (colar ou preenchimento do sistema) começam na 1ª caixa. */
  const fillFromStart = (raw: string) => {
    const clean = commit(raw)
    focusAt(clean.length >= CODE_LENGTH ? CODE_LENGTH - 1 : clean.length)
  }

  const handleInput = (index: number, raw: string) => {
    const digits = digitsOnly(raw)
    if (digits.length === 0) return
    // Preenchimento automático (one-time-code): o código inteiro chega numa caixa só.
    if (digits.length >= CODE_LENGTH) {
      fillFromStart(digits)
      return
    }
    // Erro anterior: digitar de novo substitui o código inteiro.
    const base = status === 'error' ? '' : value
    const start = status === 'error' ? 0 : index
    const chars = base.padEnd(CODE_LENGTH, ' ').split('')
    const digit = digits.charAt(digits.length - 1)
    chars[start] = digit
    const next = chars.join('').replace(/\s+$/, '')
    // Caixa no meio sem as anteriores: o código fica contíguo.
    const contiguous = next.includes(' ') ? digitsOnly(next) : next
    const clean = commit(contiguous)
    focusAt(Math.min(clean.length, CODE_LENGTH - 1))
  }

  const handleKeyDown = (index: number, event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Backspace') {
      event.preventDefault()
      if (status === 'error') {
        commit('')
        focusAt(0)
        return
      }
      if (index < value.length) {
        commit(value.slice(0, index) + value.slice(index + 1))
        focusAt(index)
      } else if (index > 0) {
        commit(value.slice(0, index - 1))
        focusAt(index - 1)
      }
      return
    }
    if (event.key === 'ArrowLeft') {
      event.preventDefault()
      focusAt(index - 1)
    } else if (event.key === 'ArrowRight') {
      event.preventDefault()
      focusAt(Math.min(index + 1, value.length))
    } else if (event.key === 'Home') {
      event.preventDefault()
      focusAt(0)
    } else if (event.key === 'End') {
      event.preventDefault()
      focusAt(Math.min(value.length, CODE_LENGTH - 1))
    }
  }

  const handlePaste = (event: ClipboardEvent<HTMLInputElement>) => {
    event.preventDefault()
    const digits = digitsOnly(event.clipboardData.getData('text'))
    if (digits.length > 0) fillFromStart(digits)
  }

  return (
    <div
      role="group"
      aria-label="Código de confirmação"
      aria-invalid={status === 'error' || undefined}
      aria-describedby={describedBy}
      className="grid grid-cols-6 gap-2"
    >
      {Array.from({ length: CODE_LENGTH }, (_, index) => {
        const char = value.charAt(index)
        return (
          <input
            key={index}
            ref={(el) => {
              inputs.current[index] = el
            }}
            type="text"
            inputMode="numeric"
            pattern="[0-9]*"
            autoComplete={index === 0 ? 'one-time-code' : 'off'}
            // O preenchimento do sistema e o "colar" chegam inteiros na 1ª caixa.
            maxLength={index === 0 ? CODE_LENGTH : 1}
            aria-label={`Dígito ${index + 1} de ${CODE_LENGTH}`}
            aria-describedby={describedBy}
            autoFocus={autoFocus && index === 0}
            disabled={disabled}
            value={char}
            onChange={(event) => handleInput(index, event.target.value)}
            onKeyDown={(event) => handleKeyDown(index, event)}
            onPaste={handlePaste}
            onFocus={(event) => event.target.select()}
            className={boxClass(status, char !== '')}
          />
        )
      })}
    </div>
  )
}

export default CodeInput
