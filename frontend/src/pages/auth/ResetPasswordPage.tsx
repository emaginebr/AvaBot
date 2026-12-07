import { useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { toast } from 'sonner'
import { AuthService } from '../../Services/AuthService'
import AuthLayout from '../../components/auth/AuthLayout'
import AuthHeading from '../../components/auth/AuthHeading'
import FormAlert from '../../components/auth/FormAlert'
import FormField from '../../components/auth/FormField'
import PasswordInput from '../../components/auth/PasswordInput'
import AuthSubmitButton from '../../components/auth/AuthSubmitButton'
import { AuthCardFooter, AuthTextLink } from '../../components/auth/AuthCardFooter'

const MIN_PASSWORD = 8
const MAX_PASSWORD = 128
const TOKEN_PREFIX = 'avabot_pwd_'
const INVALID_LINK = 'Link inválido ou expirado. Peça um novo.'

/**
 * Lê o token do fragmento (#) e o tira da barra de endereço na hora: o fragmento não vai ao
 * servidor, então o token não aparece em logs de acesso nem fica no histórico (feature 025, R4).
 */
const takeTokenFromHash = (): string => {
  const token = decodeURIComponent(window.location.hash.replace(/^#/, '')).trim()
  if (window.location.hash) {
    window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search)
  }
  return token
}

const validatePassword = (value: string): string | undefined => {
  if (!value) return 'Informe a senha nova.'
  if (value.length < MIN_PASSWORD) return `A senha deve ter ao menos ${MIN_PASSWORD} caracteres.`
  if (value.length > MAX_PASSWORD) return `A senha deve ter no máximo ${MAX_PASSWORD} caracteres.`
  return undefined
}

interface FieldErrors {
  password?: string
  confirmation?: string
}

const ResetPasswordPage = () => {
  // Lido uma vez, no primeiro render: depois disso o fragmento já saiu da URL.
  const [token] = useState(takeTokenFromHash)
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [linkError, setLinkError] = useState<string | null>(token.startsWith(TOKEN_PREFIX) ? null : INVALID_LINK)
  const [apiError, setApiError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const passwordRef = useRef<HTMLInputElement>(null)
  const confirmationRef = useRef<HTMLInputElement>(null)
  const navigate = useNavigate()

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (loading) return
    setApiError(null)

    const next: FieldErrors = {
      password: validatePassword(password),
      confirmation: confirmation === password ? undefined : 'As senhas não conferem.',
    }
    setErrors(next)
    if (next.password || next.confirmation) {
      ;(next.password ? passwordRef : confirmationRef).current?.focus()
      return
    }

    setLoading(true)
    try {
      const result = await AuthService.resetPassword({ token, newPassword: password })
      if (result.sucesso) {
        toast.success(result.mensagem || 'Senha redefinida. Entre com a senha nova.')
        navigate('/login', { replace: true })
      } else if (result.erros.length > 0 && result.mensagem !== INVALID_LINK) {
        setApiError(result.mensagem)
      } else {
        setLinkError(result.mensagem || INVALID_LINK)
      }
    } catch {
      setApiError('Erro ao conectar com o servidor.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthLayout>
      <AuthHeading title="Defina sua" highlight="senha nova" lead="Escolha uma senha com ao menos 8 caracteres." />

      {linkError ? (
        <FormAlert tone="error">{linkError}</FormAlert>
      ) : (
        <>
          {apiError && <FormAlert tone="error">{apiError}</FormAlert>}

          <form onSubmit={handleSubmit} noValidate aria-label="Definir senha nova" className="flex flex-col gap-[18px]">
            <FormField id="password" label="Senha nova" error={errors.password}>
              <PasswordInput
                ref={passwordRef}
                id="password"
                name="password"
                autoComplete="new-password"
                required
                autoFocus
                placeholder="Digite a senha nova"
                aria-describedby="password-error password-caps"
                invalid={!!errors.password}
                value={password}
                onChange={(e) => {
                  setPassword(e.target.value)
                  if (errors.password) setErrors((prev) => ({ ...prev, password: validatePassword(e.target.value) }))
                  setApiError(null)
                }}
              />
            </FormField>

            <FormField id="confirmation" label="Confirme a senha nova" error={errors.confirmation}>
              <PasswordInput
                ref={confirmationRef}
                id="confirmation"
                name="confirmation"
                autoComplete="new-password"
                required
                placeholder="Repita a senha nova"
                aria-describedby="confirmation-error"
                invalid={!!errors.confirmation}
                value={confirmation}
                onChange={(e) => {
                  setConfirmation(e.target.value)
                  if (errors.confirmation) setErrors((prev) => ({ ...prev, confirmation: undefined }))
                  setApiError(null)
                }}
              />
            </FormField>

            <AuthSubmitButton loading={loading} loadingLabel="Salvando...">
              Salvar senha nova
            </AuthSubmitButton>
          </form>
        </>
      )}

      <AuthCardFooter>
        {linkError ? (
          <p className="m-0">
            <AuthTextLink to="/esqueci-senha">Pedir outro link</AuthTextLink>
          </p>
        ) : (
          <p className="m-0">
            <AuthTextLink to="/login">Voltar para o login</AuthTextLink>
          </p>
        )}
      </AuthCardFooter>
    </AuthLayout>
  )
}

export default ResetPasswordPage
