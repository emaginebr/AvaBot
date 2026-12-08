import { useAgentMcpLogs } from '../../../hooks/useAgentMcpTokens'
import type { AgentFunctionLogInfo } from '../../../types/mcpToken'
import Button from '../ui/Button'
import { Card, CardHeader } from '../ui/Card'
import { CodeChip } from '../ui/Chip'
import DataTable from '../ui/DataTable'
import type { DataColumn } from '../ui/DataTable'
import Pagination from '../ui/Pagination'
import { EmptyState, ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'

const PAGE_SIZE = 20

const sourceLabel = (log: AgentFunctionLogInfo) => {
  const author = log.author || '—'
  return log.source === 'panel' ? `Chat do painel: ${author}` : `Token: ${author}`
}

const columns: DataColumn<AgentFunctionLogInfo>[] = [
  {
    key: 'date',
    header: 'Data',
    nowrap: true,
    cell: (log) => (
      <span className="font-ui-mono text-[12.5px] tabular-nums text-ink-2">
        {new Date(log.createdAt).toLocaleString('pt-BR')}
      </span>
    ),
  },
  { key: 'function', header: 'Função', kind: 'main', cell: (log) => <CodeChip>{log.functionName}</CodeChip> },
  { key: 'source', header: 'Origem', cell: (log) => <span className="[overflow-wrap:anywhere]">{sourceLabel(log)}</span> },
  {
    key: 'result',
    header: 'Resultado',
    cell: (log) =>
      log.success ? (
        <StatusBadge tone="ok" label="ok" />
      ) : (
        <span className="flex flex-col items-start gap-1">
          <StatusBadge tone="err" label="erro" />
          {log.errorMessage && (
            <span className="max-w-[360px] text-[12.5px] [overflow-wrap:anywhere] text-err max-md:max-w-none">
              {log.errorMessage}
            </span>
          )}
        </span>
      ),
  },
]

interface McpUsageLogCardProps {
  agentId: number
}

/** Registro de uso das funções do agente (tokens e chat do painel), últimos 90 dias. */
const McpUsageLogCard = ({ agentId }: McpUsageLogCardProps) => {
  const { items, total, page, pageSize, setPage, loading, refreshing, error, reload } = useAgentMcpLogs(agentId, PAGE_SIZE)
  const totalPages = Math.max(1, Math.ceil(total / pageSize))

  return (
    <Card as="section" aria-labelledby="mcp-registro-titulo">
      <CardHeader
        titleId="mcp-registro-titulo"
        icon="clock"
        title="Registro de uso"
        subtitle="Funções executadas pelos tokens e pelo chat do painel nos últimos 90 dias."
        actions={
          <Button size="sm" icon="refresh" onClick={reload} loading={refreshing} disabled={loading}>
            {refreshing ? 'Atualizando...' : 'Atualizar'}
          </Button>
        }
      />

      {loading ? (
        <LoadingState label="Carregando registro…" rows={4} />
      ) : error && items.length === 0 ? (
        <ErrorState title="Não foi possível carregar o registro." description={error} onRetry={reload} />
      ) : items.length === 0 ? (
        <EmptyState
          icon="clock"
          title="Nenhuma função executada"
          description="As chamadas aparecem aqui quando um assistente ou o chat do painel usar as funções do agente."
        />
      ) : (
        <>
          <DataTable
            columns={columns}
            rows={items}
            // A API não devolve id; a posição na página é estável enquanto a página está na tela.
            rowKey={(log) => `${page}|${items.indexOf(log)}`}
            caption="Registro de uso do MCP"
          />
          {totalPages > 1 && (
            <Pagination
              label="Paginação do registro de uso"
              summary={`Mostrando ${(page - 1) * pageSize + 1} a ${Math.min(page * pageSize, total)} de ${total} chamadas`}
              onPrevious={() => setPage(Math.max(1, page - 1))}
              onNext={() => setPage(Math.min(totalPages, page + 1))}
              previousDisabled={page === 1 || refreshing}
              nextDisabled={page === totalPages || refreshing}
            />
          )}
        </>
      )}
    </Card>
  )
}

export default McpUsageLogCard
