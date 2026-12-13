import { useAgentStore } from '../../stores/useAgentStore'
import AdminIcon from '../../components/admin/AdminIcon'
import type { AdminIconName } from '../../components/admin/AdminIcon'
import Button, { ButtonLink } from '../../components/admin/ui/Button'
import { Card, CardHeader, CardSection } from '../../components/admin/ui/Card'
import { CodeChip } from '../../components/admin/ui/Chip'
import KeyValueList from '../../components/admin/ui/KeyValueList'
import PageHeader from '../../components/admin/ui/PageHeader'
import { NoAgentState } from '../../components/admin/ui/States'
import StatusBadge from '../../components/admin/ui/StatusBadge'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAgentSuspension } from '../../hooks/useAgentSuspension'

const ActionItem = ({ icon, title, description, to }: { icon: AdminIconName; title: string; description: string; to: string }) => (
  <li className="flex items-center gap-3.5 border-t border-gray-100 py-3.5 first:border-t-0 first:pt-0 last:pb-0">
    <span aria-hidden="true" className="grid h-[38px] w-[38px] flex-none place-items-center rounded-[11px] bg-ava-50 text-ava-700">
      <AdminIcon name={icon} className="h-[18px] w-[18px]" />
    </span>
    <span className="min-w-0 flex-1">
      <b className="block font-medium text-ink">{title}</b>
      <span className="block text-[12.5px] text-ink-3">{description}</span>
    </span>
    <ButtonLink size="sm" to={to} aria-label={`Abrir ${title.toLowerCase()}`}>
      Abrir
    </ButtonLink>
  </li>
)

const AgentSettingsPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)
  const [confirm, confirmDialog] = useConfirm()
  const { toggle: toggleSuspension, busyId } = useAgentSuspension(confirm)

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title="Configurações do agente" description="Resumo do agente selecionado, situação e ações de manutenção." />
        <NoAgentState purpose="acessar as configurações" />
      </div>
    )
  }

  const active = selectedAgent.status === 1
  const editPath = `/admin/agents/${selectedAgent.agentId}/edit`
  const collected =
    [
      selectedAgent.collectName && 'Nome',
      selectedAgent.collectEmail && 'E-mail',
      selectedAgent.collectPhone && 'Telefone',
    ]
      .filter(Boolean)
      .join(', ') || 'Nenhum campo'

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        agentName={selectedAgent.name}
        title="Configurações do agente"
        description="Resumo do agente selecionado, situação e ações de manutenção."
        actions={
          <ButtonLink to={editPath} variant="primary" size="lg" icon="edit">
            Editar agente
          </ButtonLink>
        }
      />

      <div className="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)]">
        <Card aria-labelledby="config-resumo-titulo">
          <CardHeader
            titleId="config-resumo-titulo"
            title={selectedAgent.name}
            subtitle={selectedAgent.description || 'Sem descrição'}
            actions={
              active ? <StatusBadge tone="ok" label="Ativo" /> : <StatusBadge tone="idle" icon="power" label="Suspenso" />
            }
          />
          <KeyValueList
            items={[
              { label: 'Slug', value: <CodeChip>{selectedAgent.slug}</CodeChip> },
              { label: 'Coleta', value: collected },
              { label: 'Dono', value: selectedAgent.isOwner ? 'Você' : selectedAgent.ownerName || 'Outro membro' },
              { label: 'Criado em', value: new Date(selectedAgent.createdAt).toLocaleString('pt-BR'), numeric: true },
            ]}
          />
          {!active && (
            <CardSection>
              <p className="m-0 text-[13px] text-ink-2">
                Agente suspenso: não atende no site, no widget, no Telegram nem no WhatsApp. Os dados continuam guardados
                {selectedAgent.isOwner ? ' e você pode reativá-lo abaixo.' : '; só o dono pode reativá-lo.'}
              </p>
            </CardSection>
          )}
        </Card>

        <Card aria-labelledby="config-acoes-titulo">
          <CardHeader titleId="config-acoes-titulo" title="Ações" subtitle="Atalhos de manutenção do agente." />
          <ul className="m-0 list-none p-0">
            <ActionItem
              icon="edit"
              title="Editar agente"
              description="Alterar nome, descrição, prompt, modelo e coleta."
              to={editPath}
            />
            <ActionItem
              icon="image"
              title="Aparência"
              description="Imagem, cor, avatar, mensagem e código de instalação."
              to="/admin/appearance"
            />
            <ActionItem
              icon="user"
              title="Membros"
              description="Quem tem acesso a este agente e convites por link."
              to="/admin/members"
            />
            <ActionItem
              icon="flask"
              title="Teste do agente"
              description="Envie uma pergunta e veja a resposta e as fontes."
              to="/admin/knowledge/test"
            />
          </ul>
        </Card>
      </div>

      {selectedAgent.isOwner && (
        <Card tone={active ? 'danger' : 'default'} aria-labelledby="config-suspensao-titulo">
          <CardHeader
            titleId="config-suspensao-titulo"
            flush
            icon="power"
            iconTone={active ? 'danger' : 'ava'}
            title={active ? 'Suspender agente' : 'Reativar agente'}
            subtitle={
              active
                ? 'O agente para de atender em todos os canais, mas mantém documentos, conversas, configurações e membros. Agentes não são excluídos.'
                : 'O agente volta a atender em todos os canais, com os mesmos dados de antes.'
            }
            actions={
              <Button
                variant={active ? 'danger' : 'primary'}
                icon="power"
                onClick={() => toggleSuspension(selectedAgent)}
                loading={busyId === selectedAgent.agentId}
              >
                {active ? 'Suspender' : 'Reativar'}
              </Button>
            }
          />
        </Card>
      )}
      {confirmDialog}
    </div>
  )
}

export default AgentSettingsPage
