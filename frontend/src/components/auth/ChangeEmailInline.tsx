import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { AlertCircleIcon } from './AuthIcons'

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

interface ChangeEmailInlineProps {
  /** id do formulário (aria-controls do botão "Trocar e-mail"). */
  id: string
  currentEmail: string
  /** Envia o e-mail novo. Devolve a mensagem de erro do campo, ou null quando deu certo. */
  onSubmit: (email: string) => Promise<string | null>
  onCancel: () => void
}

/**
 * Formulário inline "Trocar e-mail" da confirmação (feature 036). Abre com o e-mail atual e o foco
 * no campo; o erro (409 "Este e-mail já tem conta.", validação) fica no próprio campo.
 */
const ChangeEmailInline = ({ id, currentEmail, onSubmit, onCancel }: ChangeEmailInlineProps) => {
  const [email, setEmail] = useState(currentEmail)
  const [error, setError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const inputRef = useRef<HTMLInputElement>(null)

  useEffect(() => {
    inputRef.current?.focus()
    inputRef.current?.select()
  }, [])

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault()
    if (sending) return
    const value = email.trim()
    if (!EMAIL_PATTERN.test(value)) {
      setError(value ? 'Informe um e-mail válido.' : 'Informe o novo e-mail.')
      inputRef.current?.focus()
      return
    }
    if (value.toLowerCase() === currentEmail.trim().toLowerCase()) {
      setError('Este já é o e-mail da conta.')
      inputRef.current?.focus()
      return
    }
    setSending(true)
    setError(null)
    try {
      const message = await onSubmit(value)
      if (message) {
        setError(message)
        inputRef.current?.focus()
      }
    } finally {
      setSending(false)
    }
  }

  const errorId = `${id}-erro`

  return (
    <form id={id} onSubmit={handleSubmit} noValidate className="mt-1 rounded-2xl border border-ava-200 bg-ava-50/60 p-4">
      <label htmlFor={`${id}-email`} className="mb-1.5 block text-[13px] font-medium text-ink">
        Novo e-mail
      </label>
      <input
        ref={inputRef}
        id={`${id}-email`}
        type="email"
        inputMode="email"
        autoComplete="email"
        autoCapitalize="off"
        spellCheck={false}
        maxLength={260}
        value={email}
        onChange={(event) => {
          setEmail(event.target.value)
          setError(null)
        }}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
        className={`h-11 w-full rounded-xl border bg-white px-3 text-[14px] text-ink outline-none ${
          error ? 'border-err focus:ring-4 focus:ring-err-bg' : 'border-gray-300 focus:border-ava-600 focus:ring-4 focus:ring-ava-100'
        }`}
      />
      {error && (
        <p id={errorId} className="mt-1.5 mb-0 flex items-center gap-1.5 text-[12.5px] text-err">
          <AlertCircleIcon className="h-3.5 w-3.5 flex-none" />
          {error}
        </p>
      )}
      <div className="mt-3 flex gap-2">
        <button
          type="submit"
          disabled={sending}
          aria-busy={sending || undefined}
          className="inline-flex min-h-11 flex-1 cursor-pointer items-center justify-center rounded-xl bg-ava-600 text-[14px] font-semibold text-white shadow-ava hover:bg-ava-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 disabled:cursor-default disabled:opacity-70"
        >
          {sending ? 'Enviando…' : 'Enviar código'}
        </button>
        <button
          type="button"
          onClick={onCancel}
          className="inline-flex min-h-11 cursor-pointer items-center justify-center rounded-xl border border-gray-200 bg-white px-4 text-[14px] font-medium text-gray-700 hover:bg-gray-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600"
        >
          Cancelar
        </button>
      </div>
    </form>
  )
}

export default ChangeEmailInline
