import { useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { toast } from 'sonner'
import { useAuthStore } from '../../stores/useAuthStore'
import { useSavedCard } from '../../hooks/useSavedCard'
import AdminIcon from '../../components/admin/AdminIcon'
import SavedCardLabel from '../../components/admin/payments/SavedCardLabel'
import { formatDateOnly } from '../../components/admin/payments/paymentFormat'
import Alert from '../../components/admin/ui/Alert'
import Button from '../../components/admin/ui/Button'
import { Card, CardFooter, CardHeader, CardSection } from '../../components/admin/ui/Card'
import Field from '../../components/admin/ui/Field'
import InlineConfirm from '../../components/admin/ui/InlineConfirm'
import { Input } from '../../components/admin/ui/Input'
import KeyValueList from '../../components/admin/ui/KeyValueList'
import PageHeader from '../../components/admin/ui/PageHeader'
import PasswordInput from '../../components/admin/ui/PasswordInput'
import Skeleton from '../../components/admin/ui/Skeleton'

const MIN_PASSWORD = 8

type PasswordErrors = Partial<Record<'current' | 'new' | 'confirm', string>>

const CARD_TITLE_ID = 'conta-cartao-titulo'
const CARD_REMOVE_ID = 'conta-cartao-remover'
const CARD_CONFIRM_ID = 'conta-cartao-confirmar'

/**
 * Cartão "Forma de pagamento" (feature 034, design §5): o cartão salvo (bandeira, final e data) com
 * "Remover cartão" numa confirmação inline, ou a nota de nenhum cartão salvo. Sem modal.
 */
const SavedCardSection = () => {
  const { card, loading, error, removing, reload, remove } = useSavedCard()
  const [confirmOpen, setConfirmOpen] = useState(false)
  const [removeError, setRemoveError] = useState<string | null>(null)

  const handleRemove = async () => {
    setRemoveError(null)
    const result = await remove()
    if (result.sucesso) {
      setConfirmOpen(false)
      toast.success('Cartão removido.')
      // O botão que abriu a confirmação não existe mais: o foco vai para o título do cartão.
      requestAnimationFrame(() => document.getElementById(CARD_TITLE_ID)?.focus())
      return
    }
    setRemoveError(result.mensagem || 'Não foi possível remover o cartão.')
  }

  let content: ReactNode
  if (loading) {
    content = <Skeleton className="h-[66px] w-full rounded-xl" />
  } else if (error && !card) {
    content = (
      <Alert
        tone="err"
        action={
          <Button size="sm" icon="refresh" onClick={reload}>
            Tentar de novo
          </Button>
        }
      >
        Não foi possível carregar a forma de pagamento.
      </Alert>
    )
  } else if (card) {
    content = (
      <>
        <div className="flex flex-wrap items-center gap-3 rounded-xl border border-gray-200 p-3.5">
          <span aria-hidden="true" className="grid h-9 w-9 flex-none place-items-center rounded-[10px] bg-ava-50 text-ava-700">
            <AdminIcon name="card" className="h-[18px] w-[18px]" />
          </span>
          <div className="min-w-0 flex-[1_1_200px]">
            <p className="m-0 text-[13.5px] font-semibold text-ink">
              <SavedCardLabel card={card} />
            </p>
            <p className="m-0 mt-0.5 text-[12.5px] text-ink-3">
              Salvo em <span className="font-ui-mono tabular-nums">{formatDateOnly(card.createdAt)}</span>
            </p>
          </div>
          {!confirmOpen && (
            <Button
              id={CARD_REMOVE_ID}
              variant="dangerGhost"
              size="sm"
              icon="trash"
              onClick={() => {
                setRemoveError(null)
                setConfirmOpen(true)
              }}
              aria-expanded={false}
              aria-controls={CARD_CONFIRM_ID}
              className="max-md:w-full"
            >
              Remover cartão
            </Button>
          )}
        </div>
        {confirmOpen && (
          <>
            {removeError && (
              <Alert tone="err" live className="mt-3.5">
                {removeError}
              </Alert>
            )}
            <InlineConfirm
              id={CARD_CONFIRM_ID}
              className="mt-3.5"
              title="Remover o cartão salvo?"
              tone="danger"
              icon="trash"
              confirmLabel="Remover"
              cancelLabel="Cancelar"
              loading={removing}
              onConfirm={() => void handleRemove()}
              onCancel={() => {
                setConfirmOpen(false)
                setRemoveError(null)
              }}
              returnFocusId={CARD_REMOVE_ID}
            >
              As assinaturas já ativas continuam cobrando no cartão delas.
            </InlineConfirm>
          </>
        )}
      </>
    )
  } else {
    content = (
      <div className="flex items-start gap-3 rounded-xl border border-dashed border-gray-200 bg-gray-50 p-3.5">
        <AdminIcon name="card" className="mt-px h-[18px] w-[18px] flex-none text-ink-3" />
        <p className="m-0 text-[13px] text-ink-2">Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito.</p>
      </div>
    )
  }

  return (
    <Card as="section" aria-labelledby={CARD_TITLE_ID} aria-busy={loading || undefined} className="lg:col-span-2">
      <CardHeader
        titleId={CARD_TITLE_ID}
        titleFocusable
        icon="card"
        title="Forma de pagamento"
        subtitle="Cartão de crédito usado nas compras de planos e tokens."
      />
      {content}
    </Card>
  )
}

const AccountPage = () => {
  const user = useAuthStore((state) => state.user)
  const refreshUser = useAuthStore((state) => state.refreshUser)
  const updateName = useAuthStore((state) => state.updateName)
  const changePassword = useAuthStore((state) => state.changePassword)

  const [name, setName] = useState(user?.name ?? '')
  const [nameError, setNameError] = useState<string | null>(null)
  const [savingName, setSavingName] = useState(false)

  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [passwordErrors, setPasswordErrors] = useState<PasswordErrors>({})
  const [savingPassword, setSavingPassword] = useState(false)

  // Sincroniza nome/e-mail com a API ao abrir a página (o storage pode estar defasado).
  useEffect(() => {
    refreshUser()
  }, [refreshUser])

  const handleSaveName = async (e: React.FormEvent) => {
    e.preventDefault()
    if (name.trim().length < 2) {
      setNameError('O nome precisa ter ao menos 2 caracteres.')
      toast.error('O nome precisa ter ao menos 2 caracteres')
      return
    }

    setSavingName(true)
    try {
      const result = await updateName(name.trim())
      if (result.sucesso) toast.success('Nome atualizado')
      else toast.error(result.mensagem || 'Não foi possível atualizar o nome')
    } catch {
      toast.error('Erro ao conectar com o servidor')
    } finally {
      setSavingName(false)
    }
  }

  const handleChangePassword = async (e: React.FormEvent) => {
    e.preventDefault()
    // Mesmas regras e mensagens de antes; o erro agora aparece também junto ao campo.
    if (!currentPassword) {
      setPasswordErrors({ current: 'Informe a senha atual.' })
      toast.error('Informe a senha atual')
      return
    }
    if (newPassword.length < MIN_PASSWORD) {
      setPasswordErrors({ new: `A nova senha deve ter ao menos ${MIN_PASSWORD} caracteres.` })
      toast.error(`A nova senha deve ter ao menos ${MIN_PASSWORD} caracteres`)
      return
    }
    if (newPassword !== confirmPassword) {
      setPasswordErrors({ confirm: 'A confirmação não confere com a nova senha.' })
      toast.error('A confirmação não confere com a nova senha')
      return
    }
    setPasswordErrors({})

    setSavingPassword(true)
    try {
      // Senhas vão só no corpo da requisição; nada delas no console.
      const result = await changePassword({ currentPassword, newPassword })
      if (result.sucesso) {
        toast.success('Senha alterada com sucesso')
        setCurrentPassword('')
        setNewPassword('')
        setConfirmPassword('')
      } else {
        toast.error(result.mensagem || 'Não foi possível alterar a senha')
      }
    } catch {
      toast.error('Erro ao conectar com o servidor')
    } finally {
      setSavingPassword(false)
    }
  }

  const clearPasswordError = (key: keyof PasswordErrors) =>
    setPasswordErrors((prev) => (prev[key] ? { ...prev, [key]: undefined } : prev))

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        title="Minha conta"
        description="Seus dados de acesso, sua senha e a forma de pagamento."
      />

      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        <Card aria-labelledby="conta-dados-titulo">
          <CardHeader titleId="conta-dados-titulo" icon="user" title="Dados da conta" subtitle="Informações do seu usuário." />
          <KeyValueList
            items={[
              { label: 'E-mail', value: user?.email ?? '—' },
              {
                label: 'Conta criada em',
                value: user?.createdAt ? new Date(user.createdAt).toLocaleDateString('pt-BR') : '—',
                numeric: Boolean(user?.createdAt),
              },
            ]}
          />
          <CardSection>
            <form onSubmit={handleSaveName} className="flex flex-col gap-4">
              <Field id="name" label="Nome" error={nameError}>
                <Input
                  type="text"
                  value={name}
                  onChange={(e) => {
                    setName(e.target.value)
                    setNameError(null)
                  }}
                  required
                  maxLength={260}
                  autoComplete="name"
                />
              </Field>
              <CardFooter note="O nome aparece no menu e no cabeçalho.">
                <Button
                  type="submit"
                  variant="primary"
                  loading={savingName}
                  disabled={name.trim() === (user?.name ?? '')}
                >
                  {savingName ? 'Salvando...' : 'Salvar nome'}
                </Button>
              </CardFooter>
            </form>
          </CardSection>
        </Card>

        <Card as="form" onSubmit={handleChangePassword} aria-labelledby="conta-senha-titulo">
          <CardHeader
            titleId="conta-senha-titulo"
            icon="lock"
            title="Alterar senha"
            subtitle="Use uma senha que você não usa em outros serviços."
          />
          <div className="flex flex-col gap-4">
            <Field id="currentPassword" label="Senha atual" required error={passwordErrors.current}>
              <PasswordInput
                value={currentPassword}
                onChange={(e) => {
                  setCurrentPassword(e.target.value)
                  clearPasswordError('current')
                }}
                required
                autoComplete="current-password"
              />
            </Field>
            <Field
              id="newPassword"
              label="Nova senha"
              required
              hint={`Ao menos ${MIN_PASSWORD} caracteres.`}
              error={passwordErrors.new}
            >
              <PasswordInput
                value={newPassword}
                onChange={(e) => {
                  setNewPassword(e.target.value)
                  clearPasswordError('new')
                }}
                required
                autoComplete="new-password"
                minLength={MIN_PASSWORD}
                maxLength={128}
              />
            </Field>
            <Field id="confirmPassword" label="Confirmar nova senha" required error={passwordErrors.confirm}>
              <Input
                type="password"
                value={confirmPassword}
                onChange={(e) => {
                  setConfirmPassword(e.target.value)
                  clearPasswordError('confirm')
                }}
                required
                autoComplete="new-password"
              />
            </Field>
          </div>
          <CardFooter>
            <Button type="submit" variant="primary" loading={savingPassword}>
              {savingPassword ? 'Alterando...' : 'Alterar senha'}
            </Button>
          </CardFooter>
        </Card>

        <SavedCardSection />

        {/* Feature 029: as chaves da conta saíram; o MCP agora é por agente. */}
        <Card as="section" id="chaves-mcp" aria-labelledby="conta-mcp-titulo" className="scroll-mt-24 lg:col-span-2">
          <CardHeader titleId="conta-mcp-titulo" icon="key" title="Assistentes de IA (MCP)" />
          <Alert tone="info">
            O MCP agora é por agente. As chaves da conta deixaram de funcionar: crie um token na{' '}
            <Link to="/admin/mcp" className="font-medium text-ava-700 underline underline-offset-2 hover:text-ava-900">
              página MCP
            </Link>{' '}
            de cada agente.
          </Alert>
        </Card>
      </div>
    </div>
  )
}

export default AccountPage
