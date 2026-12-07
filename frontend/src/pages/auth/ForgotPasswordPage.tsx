import { useRef, useState } from 'react'
import { Navigate } from 'react-router-dom'
import { useAuthStore } from '../../stores/useAuthStore'
import { AuthService } from '../../Services/AuthService'
import AuthLayout from '../../components/auth/AuthLayout'
import AuthHeading from '../../components/auth/AuthHeading'
import FormAlert from '../../components/auth/FormAlert'
import FormField from '../../components/auth/FormField'
import IconInput from '../../components/auth/IconInput'
import AuthSubmitButton from '../../components/auth/AuthSubmitButton'
import { AuthCardFooter, AuthTextLink } from '../../components/auth/AuthCardFooter'
import { MailIcon } from '../../components/auth/AuthIcons'

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
const NEUTRAL_MESSAGE = 'Se houver uma conta com este email, enviamos as instruções para redefinir a senha.'

const validateEmail = (value: string): string | undefined => {
  const v = value.trim()
  if (!v) return 'Informe seu e-mail.'
  if (!EMAIL_PATTERN.test(v)) return 'Informe um e-mail válido.'
  return undefined
}

/**
 * "Esqueci minha senha" (feature 025). Depois do envio mostra sempre a mesma mensagem neutra, exista
 * ou não a conta: a tela nunca revela quem tem conta no AvaBot.
 */
const ForgotPasswordPage = () => {
  const [email, setEmail] = useState('')
  const [error, setError] = useState<string | undefined>()
  const [apiError, setApiError] = useState<string | null>(null)
  const [sent, setSent] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const emailRef = useRef<HTMLInputElement>(null)
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)

  if (isAuthenticated) {
    return <Navigate to="/admin" replace />
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (loading) return
    setApiError(null)

    const invalid = validateEmail(email)
    setError(invalid)
    if (invalid) {
      emailRef.current?.focus()
      return
    }

    setLoading(true)
    try {
      const result = await AuthService.forgotPassword({ email: email.trim() })
      if (result.sucesso) {
        setSent(result.mensagem || NEUTRAL_MESSAGE)
      } else {
        setApiError(result.mensagem || 'Não foi possível enviar o pedido. Tente de novo.')
      }
    } catch {
      setApiError('Erro ao conectar com o servidor.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthLayout>
      <AuthHeading
        title="Esqueceu a"
        highlight="senha?"
        lead="Informe o e-mail da sua conta. Enviaremos um link para você definir uma senha nova."
      />

      {sent ? (
        <FormAlert tone="success">{sent} Confira também a caixa de spam. O link vale por 1 hora.</FormAlert>
      ) : (
        <>
          {apiError && <FormAlert tone="error">{apiError}</FormAlert>}

          <form onSubmit={handleSubmit} noValidate aria-label="Recuperar a senha" className="flex flex-col gap-[18px]">
            <FormField id="email" label="E-mail" error={error}>
              <IconInput
                ref={emailRef}
                id="email"
                name="email"
                type="email"
                inputMode="email"
                autoComplete="email"
                autoCapitalize="off"
                spellCheck={false}
                required
                autoFocus
                placeholder="Digite seu e-mail"
                aria-describedby="email-error"
                invalid={!!error}
                icon={<MailIcon className="h-full w-full" />}
                value={email}
                onChange={(e) => {
                  setEmail(e.target.value)
                  if (error) setError(validateEmail(e.target.value))
                  setApiError(null)
                }}
              />
            </FormField>

            <AuthSubmitButton loading={loading} loadingLabel="Enviando...">
              Enviar link
            </AuthSubmitButton>
          </form>
        </>
      )}

      <AuthCardFooter>
        <p className="m-0">
          Lembrou a senha? <AuthTextLink to="/login">Voltar para o login</AuthTextLink>
        </p>
      </AuthCardFooter>
    </AuthLayout>
  )
}

export default ForgotPasswordPage
