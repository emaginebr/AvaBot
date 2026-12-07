import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { toast } from 'sonner'
import { inviteLink } from '../../Services/AgentMemberService'
import { useAgentMemberStore } from '../../stores/useAgentMemberStore'
import { useAgentStore } from '../../stores/useAgentStore'
import { useAuthStore } from '../../stores/useAuthStore'
import type { AgentInviteInfo, AgentMemberInfo } from '../../types/agentMember'
import Alert from '../../components/admin/ui/Alert'
import Button from '../../components/admin/ui/Button'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import { Chip } from '../../components/admin/ui/Chip'
import DataTable from '../../components/admin/ui/DataTable'
import type { DataColumn } from '../../components/admin/ui/DataTable'
import Field from '../../components/admin/ui/Field'
import { Input } from '../../components/admin/ui/Input'
import PageHeader from '../../components/admin/ui/PageHeader'
import { EmptyState, ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import { useConfirm } from '../../components/admin/ui/useConfirm'

const PAGE_TITLE = 'Membros do agente'
const PAGE_DESCRIPTION = 'Quem tem acesso a este agente. Todo membro tem acesso total; só o dono suspende o agente e remove membros.'
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

const formatDate = (value: string) => new Date(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

const copyLink = async (token: string) => {
  try {
    await navigator.clipboard.writeText(inviteLink(token))
    toast.success('Link do convite copiado')
  } catch {
    toast.error('Não foi possível copiar. Selecione o link e copie manualmente')
  }
}

const AgentMembersPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const selectAgent = useAgentStore((state) => state.selectAgent)
  const user = useAuthStore((state) => state.user)
  const { members, invites, loading, error, load, createInvite, cancelInvite, removeMember, leave } = useAgentMemberStore()
  const navigate = useNavigate()
  const [confirm, confirmDialog] = useConfirm()

  const [email, setEmail] = useState('')
  const [emailError, setEmailError] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  // Último convite gerado: o link fica à vista para copiar.
  const [lastInvite, setLastInvite] = useState<AgentInviteInfo | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)

  const agentId = selectedAgent?.agentId
  const isOwner = !!selectedAgent?.isOwner

  useEffect(() => {
    if (agentId) load(agentId)
    setLastInvite(null)
  }, [agentId, load])

  if (!selectedAgent || !agentId) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={PAGE_TITLE} description={PAGE_DESCRIPTION} />
        <NoAgentState purpose="ver e convidar membros" />
      </div>
    )
  }

  const handleInvite = async (e: React.FormEvent) => {
    e.preventDefault()
    const trimmed = email.trim()
    if (!EMAIL_PATTERN.test(trimmed)) {
      setEmailError('Informe um e-mail válido.')
      return
    }

    setCreating(true)
    try {
      const result = await createInvite(agentId, trimmed)
      if (result.sucesso && result.dados) {
        setLastInvite(result.dados)
        setEmail('')
        // Feature 025: o convite vale mesmo quando o email não sai; aí o link fica visível para copiar.
        if (result.dados.emailStatus === 'sent') {
          toast.success(result.mensagem || 'Convite enviado por email')
        } else {
          toast.warning(result.mensagem || 'O email não pôde ser enviado. Copie o link e envie para a pessoa')
        }
      } else {
        setEmailError(result.mensagem || 'Não foi possível criar o convite.')
      }
    } catch {
      toast.error('Erro ao conectar com o servidor')
    } finally {
      setCreating(false)
    }
  }

  const handleCancel = async (invite: AgentInviteInfo) => {
    const ok = await confirm({
      title: 'Cancelar convite?',
      message: `O link enviado para ${invite.email} deixa de funcionar.`,
      confirmLabel: 'Cancelar convite',
    })
    if (!ok) return

    setBusyId(`invite-${invite.agentInviteId}`)
    try {
      const result = await cancelInvite(agentId, invite.agentInviteId)
      if (result.sucesso) {
        toast.success('Convite cancelado')
        if (lastInvite?.agentInviteId === invite.agentInviteId) setLastInvite(null)
      } else {
        toast.error(result.mensagem || 'Não foi possível cancelar o convite')
      }
    } finally {
      setBusyId(null)
    }
  }

  const handleRemove = async (member: AgentMemberInfo) => {
    const ok = await confirm({
      title: 'Remover membro?',
      message: `${member.name} (${member.email}) perde o acesso a ${selectedAgent.name} imediatamente, no painel e no MCP.`,
      confirmLabel: 'Remover',
    })
    if (!ok) return

    setBusyId(`member-${member.userId}`)
    try {
      const result = await removeMember(agentId, member.userId)
      if (result.sucesso) toast.success('Membro removido')
      else toast.error(result.mensagem || 'Não foi possível remover o membro')
    } finally {
      setBusyId(null)
    }
  }

  const handleLeave = async () => {
    const ok = await confirm({
      title: 'Sair do agente?',
      message: `Você perde o acesso a ${selectedAgent.name}. Para voltar, alguém precisa convidar você de novo.`,
      confirmLabel: 'Sair do agente',
    })
    if (!ok) return

    setBusyId('leave')
    try {
      const result = await leave(agentId)
      if (result.sucesso) {
        toast.success('Você saiu do agente')
        selectAgent(null)
        await loadAgents()
        navigate('/admin/agents')
      } else {
        toast.error(result.mensagem || 'Não foi possível sair do agente')
      }
    } finally {
      setBusyId(null)
    }
  }

  const memberColumns: DataColumn<AgentMemberInfo>[] = [
    {
      key: 'name',
      header: 'Membro',
      kind: 'main',
      cell: (member) => (
        <>
          <span className="block font-medium [overflow-wrap:anywhere] text-ink">
            {member.name}
            {member.userId === user?.userId && <span className="ml-1.5 text-[12px] font-normal text-ink-3">(você)</span>}
          </span>
          <span className="block text-[12.5px] [overflow-wrap:anywhere] text-ink-3">{member.email}</span>
        </>
      ),
    },
    {
      key: 'role',
      header: 'Papel',
      cell: (member) => (member.isOwner ? <Chip>Dono</Chip> : <span className="text-[12.5px] text-ink-2">Membro</span>),
    },
    {
      key: 'joined',
      header: 'Desde',
      nowrap: true,
      cell: (member) => <span className="font-ui-mono text-[12.5px] tabular-nums text-ink-2">{formatDate(member.joinedAt)}</span>,
    },
    {
      key: 'actions',
      header: 'Ações',
      hideHeader: true,
      kind: 'actions',
      cell: (member) =>
        isOwner &&
        !member.isOwner && (
          <Button
            size="sm"
            variant="dangerGhost"
            onClick={() => handleRemove(member)}
            loading={busyId === `member-${member.userId}`}
            aria-label={`Remover ${member.name}`}
          >
            Remover
          </Button>
        ),
    },
  ]

  const inviteColumns: DataColumn<AgentInviteInfo>[] = [
    {
      key: 'email',
      header: 'E-mail',
      kind: 'main',
      cell: (invite) => (
        <>
          <span className="block font-medium [overflow-wrap:anywhere] text-ink">{invite.email}</span>
          {invite.invitedByName && (
            <span className="block text-[12.5px] text-ink-3">Convidado por {invite.invitedByName}</span>
          )}
        </>
      ),
    },
    {
      key: 'expires',
      header: 'Válido até',
      nowrap: true,
      cell: (invite) => <span className="font-ui-mono text-[12.5px] tabular-nums text-ink-2">{formatDate(invite.expiresAt)}</span>,
    },
    {
      key: 'actions',
      header: 'Ações',
      hideHeader: true,
      kind: 'actions',
      cell: (invite) => (
        <>
          <Button size="sm" variant="ghost" icon="copy" onClick={() => copyLink(invite.token)} aria-label={`Copiar link do convite de ${invite.email}`}>
            Copiar link
          </Button>
          <Button
            size="sm"
            variant="dangerGhost"
            onClick={() => handleCancel(invite)}
            loading={busyId === `invite-${invite.agentInviteId}`}
            aria-label={`Cancelar convite de ${invite.email}`}
          >
            Cancelar
          </Button>
        </>
      ),
    },
  ]

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        title={PAGE_TITLE}
        description={PAGE_DESCRIPTION}
        actions={
          !isOwner && (
            <Button variant="dangerGhost" icon="logout" onClick={handleLeave} loading={busyId === 'leave'}>
              Sair do agente
            </Button>
          )
        }
      />

      <Card>
        <CardHeader title="Convidar pessoa" subtitle={`O convite dá acesso total a ${selectedAgent.name}.`} icon="plus" />
        <div className="flex flex-col gap-3.5">
          <Alert tone="info" icon="link">
            Nenhum e-mail é enviado: copie o link e mande pelo canal que preferir. O link vale por 7 dias, serve uma vez e só
            funciona para quem entrar com o e-mail convidado.
          </Alert>

          <form onSubmit={handleInvite} noValidate className="flex flex-col gap-3 md:flex-row md:items-start">
            <Field id="inviteEmail" label="E-mail da pessoa" error={emailError} className="flex-1">
              <Input
                type="email"
                inputMode="email"
                autoComplete="off"
                value={email}
                onChange={(e) => {
                  setEmail(e.target.value)
                  setEmailError(null)
                }}
                placeholder="nome@empresa.com"
                maxLength={260}
              />
            </Field>
            <Button type="submit" variant="primary" icon="link" loading={creating} className="md:mt-[25px]">
              {creating ? 'Gerando...' : 'Gerar convite'}
            </Button>
          </form>

          {lastInvite && (
            <div className="flex flex-col gap-2 rounded-xl border border-ava-100 bg-ava-50 px-3.5 py-3">
              <span className="text-[13px] text-ink-2">
                Link do convite para <strong className="text-ink">{lastInvite.email}</strong>
                {lastInvite.emailStatus === 'sent'
                  ? '. Enviado por email; você também pode copiar o link.'
                  : lastInvite.emailStatus
                    ? '. O email não pôde ser enviado: copie o link e envie para a pessoa.'
                    : null}
              </span>
              <div className="flex flex-col gap-2 md:flex-row md:items-center">
                <code className="min-w-0 flex-1 rounded-lg bg-white px-2.5 py-2 font-ui-mono text-[12.5px] [overflow-wrap:anywhere] text-ink select-all">
                  {inviteLink(lastInvite.token)}
                </code>
                <Button size="sm" variant="primary" icon="copy" onClick={() => copyLink(lastInvite.token)}>
                  Copiar
                </Button>
              </div>
            </div>
          )}
        </div>
      </Card>

      {loading && members.length === 0 ? (
        <LoadingState label="Carregando membros…" rows={3} />
      ) : error && members.length === 0 ? (
        <ErrorState title="Não foi possível carregar os membros" description={error} onRetry={() => load(agentId)} />
      ) : (
        <>
          <Card>
            <CardHeader title="Membros" subtitle={`${members.length} com acesso`} icon="user" />
            <DataTable columns={memberColumns} rows={members} rowKey={(m) => String(m.userId)} />
          </Card>

          <Card>
            <CardHeader title="Convites pendentes" subtitle="Ainda não aceitos e dentro da validade." icon="clock" />
            {invites.length === 0 ? (
              <EmptyState icon="link" title="Nenhum convite pendente" description="Os convites gerados aparecem aqui até serem aceitos." />
            ) : (
              <DataTable columns={inviteColumns} rows={invites} rowKey={(i) => String(i.agentInviteId)} />
            )}
          </Card>
        </>
      )}

      {confirmDialog}
    </div>
  )
}

export default AgentMembersPage
