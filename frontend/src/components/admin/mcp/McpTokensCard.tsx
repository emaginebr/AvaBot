import { useState } from 'react'
import { toast } from 'sonner'
import { useAgentMcpTokens } from '../../../hooks/useAgentMcpTokens'
import { AGENT_MCP_TOKEN_PREFIX } from '../../../types/mcpToken'
import type { AgentMcpTokenCreatedInfo, AgentMcpTokenInfo } from '../../../types/mcpToken'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import { Card, CardHeader } from '../ui/Card'
import { CodeChip } from '../ui/Chip'
import CopyField from '../ui/CopyField'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Field from '../ui/Field'
import { Input } from '../ui/Input'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import { useConfirm } from '../ui/useConfirm'

const MAX_NAME = 100

const formatDateTime = (value: string | null) =>
  value ? new Date(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : null

interface McpTokensCardProps {
  agentId: number
  /** O endereço oficial do servidor vem na resposta da criação. */
  onServerUrl: (serverUrl: string) => void
}

/** Tokens MCP do agente: criar (valor exibido uma vez), listar e revogar. */
const McpTokensCard = ({ agentId, onServerUrl }: McpTokensCardProps) => {
  const { tokens, activeCount, maxActive, loading, error, creating, revokingId, create, revoke, reload } =
    useAgentMcpTokens(agentId)

  const [formOpen, setFormOpen] = useState(false)
  const [name, setName] = useState('')
  const [nameError, setNameError] = useState<string | null>(null)
  // O valor completo vive só aqui, até a pessoa fechar o aviso; nunca no hook nem no console.
  const [created, setCreated] = useState<AgentMcpTokenCreatedInfo | null>(null)
  const [confirm, confirmDialog] = useConfirm()

  const limitReached = activeCount >= maxActive

  const closeForm = () => {
    setFormOpen(false)
    setName('')
    setNameError(null)
  }

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault()
    const trimmed = name.trim()
    if (trimmed.length === 0 || trimmed.length > MAX_NAME) {
      setNameError(`Informe um nome de até ${MAX_NAME} caracteres.`)
      toast.error(`Informe um nome de até ${MAX_NAME} caracteres`)
      return
    }

    const result = await create(trimmed)
    if (result.sucesso && result.dados) {
      setCreated(result.dados)
      if (result.dados.serverUrl) onServerUrl(result.dados.serverUrl)
      closeForm()
      toast.success('Token criado')
    } else {
      setNameError(result.mensagem || 'Não foi possível criar o token.')
      toast.error(result.mensagem || 'Não foi possível criar o token')
    }
  }

  const handleRevoke = async (token: AgentMcpTokenInfo) => {
    const ok = await confirm({
      title: 'Revogar token?',
      message: `Revogar o token ${token.name}? Assistentes que o usam perdem o acesso na hora.`,
      confirmLabel: 'Revogar',
    })
    if (!ok) return

    const result = await revoke(token.agentMcpTokenId)
    if (result.sucesso) {
      toast.success('Token revogado')
      if (created?.agentMcpTokenId === token.agentMcpTokenId) setCreated(null)
    } else {
      toast.error(result.mensagem || 'Não foi possível revogar o token')
    }
  }

  const copyToken = async (value: string) => {
    try {
      await navigator.clipboard.writeText(value)
      toast.success('Token copiado')
    } catch {
      toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.')
    }
  }

  const columns: DataColumn<AgentMcpTokenInfo>[] = [
    {
      key: 'name',
      header: 'Nome',
      kind: 'main',
      cell: (token) => (
        <span
          className={`block font-medium [overflow-wrap:anywhere] ${token.status === 'revoked' ? 'text-ink-3 line-through' : 'text-ink'}`}
        >
          {token.name}
        </span>
      ),
    },
    {
      key: 'prefix',
      header: 'Início',
      nowrap: true,
      cell: (token) => (
        <CodeChip>
          {AGENT_MCP_TOKEN_PREFIX}
          {token.tokenPrefix}…
        </CodeChip>
      ),
    },
    { key: 'createdBy', header: 'Criado por', cell: (token) => token.createdBy || '—' },
    {
      key: 'created',
      header: 'Criado em',
      nowrap: true,
      cell: (token) => <span className="font-ui-mono tabular-nums">{formatDateTime(token.createdAt)}</span>,
    },
    {
      key: 'lastUsed',
      header: 'Último uso',
      nowrap: true,
      cell: (token) =>
        token.lastUsedAt ? (
          <span className="font-ui-mono tabular-nums">{formatDateTime(token.lastUsedAt)}</span>
        ) : (
          <span className="text-ink-3">nunca usado</span>
        ),
    },
    {
      key: 'status',
      header: 'Situação',
      cell: (token) =>
        token.status === 'revoked' ? (
          <StatusBadge
            tone="idle"
            icon="x"
            label={token.revokedAt ? `Revogado em ${formatDateTime(token.revokedAt)}` : 'Revogado'}
          />
        ) : (
          <StatusBadge tone="ok" label="Ativo" />
        ),
    },
    {
      key: 'actions',
      header: 'Ações',
      hideHeader: true,
      kind: 'actions',
      cell: (token) =>
        token.status === 'active' && (
          <Button
            size="sm"
            variant="dangerGhost"
            onClick={() => handleRevoke(token)}
            loading={revokingId === token.agentMcpTokenId}
            aria-label={`Revogar o token ${token.name}`}
          >
            {revokingId === token.agentMcpTokenId ? 'Revogando...' : 'Revogar'}
          </Button>
        ),
    },
  ]

  return (
    <Card as="section" aria-labelledby="mcp-tokens-titulo">
      <CardHeader
        titleId="mcp-tokens-titulo"
        icon="key"
        title="Tokens do agente"
        subtitle={
          <span className="tabular-nums" aria-live="polite">
            {activeCount} de {maxActive} tokens ativos
          </span>
        }
        actions={
          !formOpen && (
            <Button
              variant="primary"
              icon="plus"
              onClick={() => setFormOpen(true)}
              disabled={loading || limitReached}
              title={limitReached ? `Limite de ${maxActive} tokens ativos por agente.` : undefined}
            >
              Criar token
            </Button>
          )
        }
      />

      <div className="flex flex-col gap-[18px]">
        {limitReached && !loading && (
          <Alert tone="warn">Limite de {maxActive} tokens ativos por agente. Revogue um token para criar outro.</Alert>
        )}

        {created && (
          <Alert
            tone="ok"
            icon="key"
            live
            action={
              <Button size="sm" variant="ghost" onClick={() => setCreated(null)}>
                Já copiei
              </Button>
            }
          >
            <p className="m-0 mb-2 font-medium">Token &ldquo;{created.name}&rdquo; criado.</p>
            <CopyField value={created.token} onCopy={() => copyToken(created.token)} ariaLabel="Copiar o token" />
            <p className="m-0 mt-2 text-[12.5px]">Este valor não aparece de novo.</p>
          </Alert>
        )}

        {formOpen && (
          <form onSubmit={handleCreate} noValidate className="flex flex-col gap-3 md:flex-row md:items-start">
            <Field
              id="mcpTokenName"
              label="Nome"
              hint="Ex.: o assistente ou a pessoa que vai usar o token."
              error={nameError}
              className="flex-1"
            >
              <Input
                type="text"
                value={name}
                onChange={(e) => {
                  setName(e.target.value)
                  setNameError(null)
                }}
                placeholder="Ex.: Claude do Rodrigo"
                maxLength={MAX_NAME}
                autoFocus
              />
            </Field>
            <div className="flex gap-2 md:mt-[25px]">
              <Button type="submit" variant="primary" loading={creating}>
                {creating ? 'Criando...' : 'Criar'}
              </Button>
              <Button type="button" onClick={closeForm} disabled={creating}>
                Cancelar
              </Button>
            </div>
          </form>
        )}

        {loading ? (
          <LoadingState label="Carregando tokens…" rows={3} />
        ) : error ? (
          <ErrorState title="Não foi possível carregar os tokens." description={error} onRetry={reload} />
        ) : tokens.length === 0 ? (
          <EmptyState
            icon="key"
            title="Nenhum token criado"
            description="Crie um token e cole a configuração no seu assistente."
          />
        ) : (
          <DataTable
            columns={columns}
            rows={tokens}
            rowKey={(token) => token.agentMcpTokenId}
            caption="Tokens MCP do agente"
          />
        )}
      </div>

      {confirmDialog}
    </Card>
  )
}

export default McpTokensCard
