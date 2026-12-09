import { useEffect, useRef, useState } from 'react'
import { Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import AuthLayout from '../../components/auth/AuthLayout'
import AuthHeading from '../../components/auth/AuthHeading'
import ChangeEmailInline from '../../components/auth/ChangeEmailInline'
import CodeInput from '../../components/auth/CodeInput'
import type { CodeInputHandle, CodeInputStatus } from '../../components/auth/CodeInput'
import FormAlert from '../../components/auth/FormAlert'
import ResendCodeButton from '../../components/auth/ResendCodeButton'
import SignupStepIndicator from '../../components/auth/SignupStepIndicator'
import { CheckIcon, LogoutIcon, MailIcon, PencilIcon, RefreshIcon } from '../../components/auth/AuthIcons'
import { usePrefersReducedMotion, useNow } from '../../hooks/useMediaPreferences'
import { parseServerDate } from '../../lib/serverDate'
import { AuthService, VERIFY_EMAIL_PATH } from '../../Services/AuthService'
import { useAuthStore } from '../../stores/useAuthStore'
import { safeRedirect } from '../../utils/safeRedirect'

const CHANGE_FORM_ID = 'trocar-email'
const HINT_ID = 'codigo-dica'
const ERROR_ID = 'codigo-erro'
const CONNECTION_ERROR = 'Erro ao conectar com o servidor.'

interface CodeError {
  message: string
  detail?: string
}

const attemptsText = (n: number) => (n === 1 ? 'Você ainda tem 1 tentativa.' : `Você ainda tem ${n} tentativas.`)

/**
 * Etapa 2 do cadastro (feature 036, design/verify-email): código de 6 dígitos enviado por e-mail.
 * Aceita a conta pendente (`ProtectedRoute allowPendingEmail`). Confirmado, vai ao `redirect`
 * (ex.: convite) ou a `/admin`, onde uma conta sem agente cai no wizard do primeiro agente.
 */
const VerifyEmailPage = () => {
  const [searchParams] = useSearchParams()
  const redirectParam = safeRedirect(searchParams.get('redirect'))
  const target = redirectParam.startsWith(VERIFY_EMAIL_PATH) ? '/admin' : redirectParam
  const navigate = useNavigate()
  const reduceMotion = usePrefersReducedMotion()
  const now = useNow()

  const user = useAuthStore((state) => state.user)
  const confirmEmail = useAuthStore((state) => state.confirmEmail)
  const resendCode = useAuthStore((state) => state.resendCode)
  const changeEmail = useAuthStore((state) => state.changeEmail)
  const setEmailVerified = useAuthStore((state) => state.setEmailVerified)
  const logout = useAuthStore((state) => state.logout)

  const [email, setEmail] = useState(user?.email ?? '')
  const [code, setCode] = useState('')
  const [codeStatus, setCodeStatus] = useState<CodeInputStatus>('idle')
  const [codeError, setCodeError] = useState<CodeError | null>(null)
  const [errorKey, setErrorKey] = useState(0)
  // Muda quando as caixas devem receber o foco depois de renderizadas (erro, código novo).
  const [focusKey, setFocusKey] = useState(0)
  const [initiallyVerified] = useState(() => user?.emailVerified === true)
  const [requiresNewCode, setRequiresNewCode] = useState(false)
  const [resendAt, setResendAt] = useState<number | null>(null)
  const [sending, setSending] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)
  const [warning, setWarning] = useState<string | null>(null)
  const [changing, setChanging] = useState(false)
  const [confirmed, setConfirmed] = useState(false)
  // A conta já estava confirmada ao abrir a tela (ou o servidor respondeu 409).
  const [alreadyVerified, setAlreadyVerified] = useState(false)

  const codeRef = useRef<CodeInputHandle>(null)
  const changeButtonRef = useRef<HTMLButtonElement>(null)
  const successTitleRef = useRef<HTMLHeadingElement>(null)
  const submittingRef = useRef(false)

  // Recarregar a tela restaura o e-mail e a contagem do reenvio.
  useEffect(() => {
    let alive = true
    AuthService.getEmailVerification()
      .then((result) => {
        if (!alive || !result.sucesso || !result.dados) return
        if (result.dados.emailVerified) {
          setEmailVerified(true)
          setAlreadyVerified(true)
          return
        }
        setEmail(result.dados.email)
        setResendAt(parseServerDate(result.dados.resendAvailableAt))
      })
      .catch(() => {
        // Sem conexão: a tela segue com o e-mail guardado; o reenvio fica liberado.
      })
    return () => {
      alive = false
    }
  }, [setEmailVerified])

  // Código errado: as caixas ficam selecionadas e o foco volta à 1ª.
  useEffect(() => {
    if (focusKey > 0) codeRef.current?.focusFirst()
  }, [focusKey])

  // Sucesso: o título recebe o foco e, depois de ~800 ms, abre o painel.
  useEffect(() => {
    if (!confirmed) return
    successTitleRef.current?.focus()
    const timer = setTimeout(
      () => {
        toast.success('E-mail confirmado!')
        navigate(target, { replace: true })
      },
      reduceMotion ? 0 : 800,
    )
    return () => clearTimeout(timer)
  }, [confirmed, navigate, reduceMotion, target])

  if (alreadyVerified || initiallyVerified) {
    return <Navigate to={target} replace />
  }

  const showCodeError = (error: CodeError) => {
    setCodeError(error)
    setCodeStatus('error')
    setErrorKey((k) => k + 1)
    setFocusKey((k) => k + 1)
  }

  const handleComplete = async (value: string) => {
    if (submittingRef.current || requiresNewCode) return
    submittingRef.current = true
    setCodeStatus('disabled')
    setCodeError(null)
    setNotice(null)
    try {
      const result = await confirmEmail(value)
      if (result.sucesso) {
        setCodeStatus('success')
        setConfirmed(true)
        return
      }
      if (result.status === 400 && result.falha) {
        if (result.falha.requiresNewCode) {
          setRequiresNewCode(true)
          setCodeStatus('disabled')
          setCode('')
          setCodeError({ message: 'Código inválido ou vencido.', detail: 'Peça um novo código.' })
          return
        }
        showCodeError({ message: 'Código inválido ou vencido.', detail: attemptsText(result.falha.attemptsLeft) })
        return
      }
      showCodeError({ message: result.mensagem || 'Não foi possível confirmar o e-mail.' })
    } catch {
      showCodeError({ message: CONNECTION_ERROR })
    } finally {
      submittingRef.current = false
    }
  }

  const handleResend = async () => {
    if (sending) return
    setSending(true)
    setWarning(null)
    setNotice(null)
    try {
      const result = await resendCode()
      if (result.sucesso && result.dados) {
        setResendAt(parseServerDate(result.dados.resendAvailableAt))
        setRequiresNewCode(false)
        setCode('')
        setCodeStatus('idle')
        setCodeError(null)
        setNotice('Enviamos um novo código.')
        setFocusKey((k) => k + 1)
        return
      }
      if (result.status === 409) {
        setEmailVerified(true)
        setAlreadyVerified(true)
        return
      }
      if (result.status === 429) {
        setWarning(result.mensagem)
        if (result.falha?.resendAvailableAt) setResendAt(parseServerDate(result.falha.resendAvailableAt))
        return
      }
      setWarning(result.mensagem || 'Não foi possível reenviar o código.')
    } catch {
      setWarning(CONNECTION_ERROR)
    } finally {
      setSending(false)
    }
  }

  const handleChangeEmail = async (newEmail: string): Promise<string | null> => {
    setWarning(null)
    setNotice(null)
    try {
      const result = await changeEmail(newEmail)
      if (result.sucesso && result.dados) {
        setEmail(result.dados.user.email)
        setResendAt(parseServerDate(result.dados.resendAvailableAt))
        setChanging(false)
        setRequiresNewCode(false)
        setCode('')
        setCodeStatus('idle')
        setCodeError(null)
        setNotice(`Enviamos um código para ${result.dados.user.email}.`)
        setFocusKey((k) => k + 1)
        return null
      }
      if (result.status === 409 && /confirmad/i.test(result.mensagem)) {
        setEmailVerified(true)
        setAlreadyVerified(true)
        return null
      }
      if (result.status === 409) return 'Este e-mail já tem conta.'
      if (result.status === 429) {
        if (result.falha?.resendAvailableAt) setResendAt(parseServerDate(result.falha.resendAvailableAt))
        return result.mensagem
      }
      return result.erros[0] || result.mensagem || 'Não foi possível trocar o e-mail.'
    } catch {
      return CONNECTION_ERROR
    }
  }

  const handleLogout = () => {
    logout()
    navigate('/login', { replace: true })
  }

  // ---------- H. Sucesso ----------
  if (confirmed) {
    return (
      <AuthLayout>
        <div className="text-center">
          <SignupStepIndicator step={2} label="concluída" done />
          <span aria-hidden="true" className="mx-auto mb-3 grid h-14 w-14 place-items-center rounded-full bg-ok-bg text-ok">
            <CheckIcon className="h-7 w-7" />
          </span>
          <h1 ref={successTitleRef} tabIndex={-1} className="m-0 font-brand text-[26px] font-semibold tracking-[-0.02em] outline-none">
            E-mail confirmado!
          </h1>
          <p role="status" className="mt-1.5 text-[14px] text-ink-2">
            Abrindo o painel…
          </p>
          <div aria-hidden="true" className="mt-5 grid grid-cols-6 gap-2">
            {code
              .padEnd(6, ' ')
              .split('')
              .map((digit, i) => (
                <span key={i} className="grid h-14 place-items-center rounded-xl border border-ok bg-ok-bg font-ui-mono text-2xl text-ok">
                  {digit.trim()}
                </span>
              ))}
          </div>
        </div>
      </AuthLayout>
    )
  }

  const resendAvailable = resendAt == null || resendAt <= now

  return (
    <AuthLayout>
      <SignupStepIndicator step={2} label="Confirme seu e-mail" />
      <span aria-hidden="true" className="mb-3 grid h-12 w-12 place-items-center rounded-2xl bg-ava-50 text-ava-600 ring-1 ring-ava-200">
        <MailIcon className="h-6 w-6" />
      </span>
      <AuthHeading
        top={<></>}
        title="Confirme seu"
        highlight="e-mail"
        leadClassName="mb-0"
        lead={
          <>
            Enviamos um código de 6 dígitos para <b className="font-semibold break-all text-ink">{email || 'o seu e-mail'}</b>.
          </>
        }
      />
      <button
        ref={changeButtonRef}
        type="button"
        aria-expanded={changing}
        aria-controls={CHANGE_FORM_ID}
        onClick={() => setChanging((open) => !open)}
        className="mt-1 inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-lg text-[13.5px] font-medium text-ava-700 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600"
      >
        <PencilIcon className="h-3.5 w-3.5" />
        Trocar e-mail
      </button>

      {changing ? (
        <ChangeEmailInline
          id={CHANGE_FORM_ID}
          currentEmail={email}
          onSubmit={handleChangeEmail}
          onCancel={() => {
            setChanging(false)
            changeButtonRef.current?.focus()
          }}
        />
      ) : (
        <>
          {notice && (
            <div className="mt-3">
              <FormAlert tone="success">{notice}</FormAlert>
            </div>
          )}
          {warning && (
            <div role="alert" className="mt-3 flex items-start gap-2.5 rounded-xl border border-warn/30 bg-warn-bg px-3.5 py-3 text-[13.5px] text-[#6b3f00]">
              <span className="m-0">{warning}</span>
            </div>
          )}
          {codeError && (
            <div id={ERROR_ID} className="mt-3 [&>div]:mb-0">
              <FormAlert key={errorKey} tone="error">
                {codeError.message}
                {codeError.detail && <span className="block text-[12.5px]">{codeError.detail}</span>}
              </FormAlert>
            </div>
          )}

          <fieldset className="m-0 mt-3 min-w-0 border-0 p-0">
            <legend className="mb-2 p-0 text-[13px] font-medium text-ink">Código de confirmação</legend>
            <CodeInput
              ref={codeRef}
              value={code}
              onChange={(value) => {
                setCode(value)
                if (codeStatus === 'error') {
                  setCodeStatus('idle')
                  setCodeError(null)
                }
              }}
              onComplete={(value) => void handleComplete(value)}
              status={requiresNewCode ? 'disabled' : codeStatus}
              describedBy={codeError ? ERROR_ID : HINT_ID}
              autoFocus
            />
            <p id={HINT_ID} className="mt-2 mb-0 text-[12.5px] text-ink-3">
              {requiresNewCode
                ? 'Os campos voltam ao normal quando o novo código for enviado.'
                : 'O código vale por 15 minutos. Ele é enviado sozinho ao completar os 6 dígitos.'}
            </p>
          </fieldset>

          {requiresNewCode && resendAvailable ? (
            <button
              type="button"
              onClick={() => void handleResend()}
              disabled={sending}
              aria-busy={sending || undefined}
              className="mt-4 inline-flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-xl bg-ava-600 text-[15px] font-semibold text-white shadow-ava hover:bg-ava-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 disabled:cursor-default disabled:opacity-70"
            >
              <RefreshIcon className={`h-4 w-4 ${sending ? 'motion-safe:animate-spin' : ''}`} />
              {sending ? 'Enviando…' : 'Enviar um novo código'}
            </button>
          ) : (
            <ResendCodeButton availableAt={resendAt} sending={sending} onResend={() => void handleResend()} />
          )}
        </>
      )}

      <div className="mt-5 flex justify-center border-t border-gray-100 pt-3.5">
        <button
          type="button"
          onClick={handleLogout}
          className="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-lg px-3 text-[13.5px] font-medium text-ink-2 hover:bg-gray-50 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600"
        >
          <LogoutIcon className="h-4 w-4" />
          Sair
        </button>
      </div>
    </AuthLayout>
  )
}

export default VerifyEmailPage
