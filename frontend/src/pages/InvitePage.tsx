import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { toast } from 'sonner'
import { InviteService } from '../Services/InviteService'
import { useAgentStore } from '../stores/useAgentStore'
import { useAuthStore } from '../stores/useAuthStore'
import type { InvitePreviewInfo } from '../types/agentMember'
import AuthLayout from '../components/auth/AuthLayout'
import AuthHeading from '../components/auth/AuthHeading'
import FormAlert from '../components/auth/FormAlert'
import AuthSubmitButton from '../components/auth/AuthSubmitButton'
import { AuthCardFooter, AuthTextLink } from '../components/auth/AuthCardFooter'

const sameEmail = (a: string | undefined, b: string) => (a ?? '').trim().toLowerCase() === b.trim().toLowerCase()

const linkButton =
  'inline-flex min-h-[46px] w-full items-center justify-center rounded-xl border text-[14.5px] font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-offset-3 focus-visible:outline-ava-600'

/**
 * Página pública do link de convite (feature 023). Mostra o agente e quem convidou; o aceite
 * exige entrar com a conta do e-mail convidado. Nada aqui revela dados de um convite inválido.
 */
const InvitePage = () => {
  const { token = '' } = useParams()
  const navigate = useNavigate()
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  const user = useAuthStore((state) => state.user)
  const logout = useAuthStore((state) => state.logout)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const selectAgent = useAgentStore((state) => state.selectAgent)

  const [preview, setPreview] = useState<InvitePreviewInfo | null>(null)
  const [invalid, setInvalid] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [accepting, setAccepting] = useState(false)
  const [acceptError, setAcceptError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    setLoading(true)
    InviteService.preview(token)
      .then((result) => {
        if (!active) return
        if (result.sucesso && result.dados) setPreview(result.dados)
        else setInvalid(result.mensagem || 'Convite inválido ou expirado')
      })
      .catch(() => active && setInvalid('Erro ao conectar com o servidor'))
      .finally(() => active && setLoading(false))
    return () => {
      active = false
    }
  }, [token])

  const here = `/convite/${token}`
  const redirect = encodeURIComponent(here)

  const handleAccept = async (e: React.FormEvent) => {
    e.preventDefault()
    if (accepting) return
    setAccepting(true)
    setAcceptError(null)
    try {
      const result = await InviteService.accept(token)
      if (result.sucesso && result.dados) {
        toast.success(`Agora você tem acesso a ${result.dados.name}`)
        await loadAgents()
        selectAgent(result.dados)
        navigate('/admin', { replace: true })
      } else {
        setAcceptError(result.mensagem || 'Não foi possível aceitar o convite.')
      }
    } catch {
      setAcceptError('Erro ao conectar com o servidor.')
    } finally {
      setAccepting(false)
    }
  }

  const handleSwitchAccount = () => {
    logout()
    navigate(`/login?redirect=${redirect}`, { replace: true })
  }

  if (loading) {
    return (
      <AuthLayout>
        <p role="status" className="text-center text-[14px] text-[#475069]">Carregando convite…</p>
      </AuthLayout>
    )
  }

  if (!preview) {
    return (
      <AuthLayout>
        <AuthHeading badge="Convite" title="Convite" highlight="indisponível" lead="Peça um novo link a quem convidou você." />
        <FormAlert tone="warning">{invalid}</FormAlert>
        <AuthCardFooter>
          <span>
            Já tem conta? <AuthTextLink to="/login">Entrar</AuthTextLink>
          </span>
        </AuthCardFooter>
      </AuthLayout>
    )
  }

  const emailMatches = isAuthenticated && sameEmail(user?.email, preview.email)
  const expires = new Date(preview.expiresAt).toLocaleDateString('pt-BR')

  return (
    <AuthLayout>
      <AuthHeading
        badge="Convite"
        title="Você foi convidado para"
        highlight={preview.agentName}
        lead={
          <>
            {preview.invitedByName ? <strong>{preview.invitedByName}</strong> : 'Um membro'} convidou{' '}
            <strong>{preview.email}</strong> para gerenciar este agente no AvaBot. Válido até {expires}.
          </>
        }
      />

      {acceptError && <FormAlert tone="error">{acceptError}</FormAlert>}

      {emailMatches ? (
        <form onSubmit={handleAccept} aria-label="Aceitar convite">
          <AuthSubmitButton loading={accepting} loadingLabel="Aceitando...">
            Aceitar convite
          </AuthSubmitButton>
        </form>
      ) : isAuthenticated ? (
        <div className="flex flex-col gap-3">
          <FormAlert tone="warning">
            Você entrou como <strong>{user?.email}</strong>, mas o convite é para <strong>{preview.email}</strong>.
          </FormAlert>
          <button
            type="button"
            onClick={handleSwitchAccount}
            className={`${linkButton} cursor-pointer border-ava-600 bg-ava-600 text-white hover:bg-ava-700`}
          >
            Sair e entrar com {preview.email}
          </button>
        </div>
      ) : (
        <div className="flex flex-col gap-3">
          <Link
            to={`/login?redirect=${redirect}`}
            className={`${linkButton} border-ava-600 bg-ava-600 text-white hover:bg-ava-700`}
          >
            Entrar para aceitar
          </Link>
          <Link
            to={`/register?redirect=${redirect}&email=${encodeURIComponent(preview.email)}`}
            className={`${linkButton} border-gray-200 bg-white text-ava-700 hover:bg-ava-50`}
          >
            Criar conta com {preview.email}
          </Link>
        </div>
      )}
    </AuthLayout>
  )
}

export default InvitePage
