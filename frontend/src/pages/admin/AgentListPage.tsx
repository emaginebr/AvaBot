import { useEffect } from 'react'
import { toast } from 'sonner'
import { useAgentStore } from '../../stores/useAgentStore'
import { AgentImageService } from '../../Services/AgentImageService'
import type { AgentInfo } from '../../types/agent'
import Button, { ButtonLink } from '../../components/admin/ui/Button'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import { Chip, CodeChip } from '../../components/admin/ui/Chip'
import DataTable from '../../components/admin/ui/DataTable'
import type { DataColumn } from '../../components/admin/ui/DataTable'
import PageHeader from '../../components/admin/ui/PageHeader'
import { EmptyState, ErrorState, LoadingState } from '../../components/admin/ui/States'
import StatusBadge from '../../components/admin/ui/StatusBadge'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAgentSuspension } from '../../hooks/useAgentSuspension'

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

const AgentListPage = () => {
  const { agents, loading, error, loadAgents } = useAgentStore()
  const [confirm, confirmDialog] = useConfirm()

  useEffect(() => {
    loadAgents()
  }, [loadAgents])

  useEffect(() => {
    if (error) toast.error(error)
  }, [error])

  const { toggle: toggleSuspension, busyId } = useAgentSuspension(confirm)

  const columns: DataColumn<AgentInfo>[] = [
    {
      key: 'name',
      header: 'Nome',
      kind: 'main',
      cell: (agent) => (
        <span className="flex items-start gap-3">
          <img
            src={AgentImageService.resolveUrl(agent.imageUrl)}
            alt=""
            className="mt-px h-8 w-8 flex-none rounded-full bg-ava-50 object-cover ring-1 ring-gray-200"
          />
          <span className="min-w-0">
            <span className="block font-medium [overflow-wrap:anywhere] text-ink">{agent.name}</span>
            {agent.description && (
              <span className="mt-px line-clamp-2 block max-w-[420px] text-[12.5px] [overflow-wrap:anywhere] text-ink-3 max-md:max-w-none">
                {agent.description}
              </span>
            )}
          </span>
        </span>
      ),
    },
    { key: 'slug', header: 'Slug', cell: (agent) => <CodeChip>{agent.slug}</CodeChip> },
    { key: 'plan', header: 'Plano', cell: (agent) => (agent.planName ? <Chip>{agent.planName}</Chip> : <span className="text-ink-3">—</span>) },
    {
      key: 'access',
      header: 'Acesso',
      cell: (agent) =>
        agent.isOwner ? (
          <Chip>Dono</Chip>
        ) : (
          <span className="text-[12.5px] text-ink-3">
            Compartilhado{agent.ownerName ? ` por ${agent.ownerName}` : ''}
          </span>
        ),
    },
    {
      key: 'status',
      header: 'Situação',
      cell: (agent) =>
        agent.status === 1 ? (
          <StatusBadge tone="ok" label="Ativo" />
        ) : (
          <StatusBadge tone="idle" icon="power" label="Suspenso" />
        ),
    },
    {
      key: 'collect',
      header: 'Coleta',
      cell: (agent) =>
        !agent.collectName && !agent.collectEmail && !agent.collectPhone ? (
          <span className="text-[12.5px] text-ink-3">Nenhum</span>
        ) : (
          <span className="inline-flex flex-wrap justify-end gap-1 md:justify-start">
            {agent.collectName && <Chip>Nome</Chip>}
            {agent.collectEmail && <Chip>E-mail</Chip>}
            {agent.collectPhone && <Chip>Telefone</Chip>}
          </span>
        ),
    },
    {
      key: 'actions',
      header: 'Ações',
      hideHeader: true,
      kind: 'actions',
      cell: (agent) => (
        <>
          <ButtonLink size="sm" icon="edit" to={`/admin/agents/${agent.agentId}/edit`} aria-label={`Editar ${agent.name}`}>
            Editar
          </ButtonLink>
          {agent.isOwner && (
            <Button
              size="sm"
              variant={agent.status === 1 ? 'dangerGhost' : 'ghost'}
              icon="power"
              onClick={() => toggleSuspension(agent)}
              loading={busyId === agent.agentId}
              aria-label={`${agent.status === 1 ? 'Suspender' : 'Reativar'} ${agent.name}`}
            >
              {agent.status === 1 ? 'Suspender' : 'Reativar'}
            </Button>
          )}
        </>
      ),
    },
  ]

  const activeCount = agents.filter((a) => a.status === 1).length

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        title="Meus agentes"
        description="Gerencie seus agentes de atendimento: crie, edite, ative ou desative e remova."
        actions={
          <ButtonLink to="/admin/agents/new" variant="primary" size="lg" icon="plus">
            Novo agente
          </ButtonLink>
        }
      />

      <Card aria-labelledby="agentes-lista-titulo">
        <CardHeader
          titleId="agentes-lista-titulo"
          title="Agentes cadastrados"
          subtitle={
            agents.length > 0
              ? `${plural(agents.length, 'agente', 'agentes')} · ${plural(activeCount, 'ativo', 'ativos')}`
              : undefined
          }
        />
        {loading ? (
          <LoadingState label="Carregando agentes…" rows={4} />
        ) : error && agents.length === 0 ? (
          <ErrorState title="Não foi possível carregar os agentes." description={error} onRetry={() => loadAgents()} />
        ) : agents.length === 0 ? (
          <EmptyState
            icon="bot"
            title="Nenhum agente cadastrado"
            description="Crie o primeiro agente para começar a atender pelo site, Telegram ou WhatsApp."
            action={
              <ButtonLink to="/admin/agents/new" variant="primary" icon="plus">
                Criar primeiro agente
              </ButtonLink>
            }
          />
        ) : (
          <DataTable columns={columns} rows={agents} rowKey={(agent) => agent.agentId} caption="Agentes cadastrados" />
        )}
      </Card>
      {confirmDialog}
    </div>
  )
}

export default AgentListPage
