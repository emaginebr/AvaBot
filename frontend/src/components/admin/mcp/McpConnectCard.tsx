import { useState } from 'react'
import { toast } from 'sonner'
import AdminIcon from '../AdminIcon'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import { Card, CardHeader } from '../ui/Card'
import CodeBlock from '../ui/CodeBlock'
import CopyField from '../ui/CopyField'
import Tabs, { TabPanel } from '../ui/Tabs'

/** Marcador do token nos exemplos: o valor real só aparece uma vez, ao criar. */
const TOKEN_PLACEHOLDER = '<token>'

type ClientTab = 'claude-code' | 'claude-desktop' | 'cursor' | 'vscode'

const TABS: { id: ClientTab; label: string }[] = [
  { id: 'claude-code', label: 'Claude Code' },
  { id: 'claude-desktop', label: 'Claude Desktop' },
  { id: 'cursor', label: 'Cursor' },
  { id: 'vscode', label: 'VS Code' },
]

const snippetFor = (tab: ClientTab, serverUrl: string): string => {
  const bearer = `Bearer ${TOKEN_PLACEHOLDER}`
  switch (tab) {
    case 'claude-code':
      return `claude mcp add --transport http avabot ${serverUrl} --header "Authorization: ${bearer}"`
    case 'claude-desktop':
      return JSON.stringify(
        {
          mcpServers: {
            avabot: {
              command: 'npx',
              args: ['-y', 'mcp-remote', serverUrl, '--header', 'Authorization:${AUTH_HEADER}'],
              env: { AUTH_HEADER: bearer },
            },
          },
        },
        null,
        2,
      )
    case 'cursor':
      return JSON.stringify({ mcpServers: { avabot: { url: serverUrl, headers: { Authorization: bearer } } } }, null, 2)
    case 'vscode':
      return JSON.stringify(
        { servers: { avabot: { type: 'http', url: serverUrl, headers: { Authorization: bearer } } } },
        null,
        2,
      )
  }
}

const HINTS: Record<ClientTab, string> = {
  'claude-code': 'Rode no terminal, na pasta do projeto ou com --scope user.',
  'claude-desktop': 'Arquivo claude_desktop_config.json (Configurações > Desenvolvedor > Editar configuração). Requer Node.js.',
  cursor: 'Arquivo .cursor/mcp.json (projeto) ou ~/.cursor/mcp.json (global).',
  vscode: 'Arquivo .vscode/mcp.json do workspace.',
}

const copyText = async (value: string, label: string) => {
  try {
    await navigator.clipboard.writeText(value)
    toast.success(`${label} copiado`)
  } catch {
    toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.')
  }
}

interface McpConnectCardProps {
  serverUrl: string
}

/** "Conectar um assistente": endereço do servidor e exemplos de configuração com o token. */
const McpConnectCard = ({ serverUrl }: McpConnectCardProps) => {
  const [tab, setTab] = useState<ClientTab>('claude-code')
  const snippet = snippetFor(tab, serverUrl)

  return (
    <Card as="section" aria-labelledby="mcp-conectar-titulo">
      <CardHeader
        titleId="mcp-conectar-titulo"
        icon="plug"
        title="Conectar um assistente"
        subtitle="Use o Claude, o Cursor, o VS Code ou outro assistente compatível com MCP para gerenciar este agente por conversa."
      />

      <div className="flex flex-col gap-[18px]">
        <div className="flex flex-col gap-1.5">
          <span className="text-[13px] font-medium text-ink">Endereço do servidor MCP</span>
          <CopyField
            value={serverUrl}
            onCopy={() => copyText(serverUrl, 'Endereço')}
            ariaLabel="Copiar endereço do servidor MCP"
          />
        </div>

        <div>
          <p className="m-0 mb-2 text-[13px] font-medium text-ink">Exemplo de configuração</p>
          <Tabs idPrefix="mcp-exemplo" label="Assistente" items={TABS} value={tab} onChange={setTab} />
          <TabPanel idPrefix="mcp-exemplo" tabId={tab} className="flex flex-col gap-2.5">
            <CodeBlock wrap>{snippet}</CodeBlock>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <p className="m-0 text-[12.5px] text-ink-3">
                {HINTS[tab]} Troque <code className="font-ui-mono">{TOKEN_PLACEHOLDER}</code> pelo valor do token.
              </p>
              <Button size="sm" icon="copy" onClick={() => copyText(snippet, 'Exemplo')}>
                Copiar exemplo
              </Button>
            </div>
          </TabPanel>
        </div>

        <Alert tone="info" icon="shield">
          O token opera só este agente. O assistente nunca lê nem grava credenciais, e as ações exclusivas do dono
          continuam no painel. Passo a passo em{' '}
          <a
            href="https://github.com/emaginebr/AvaBot/blob/main/docs/MCP_SETUP.md"
            target="_blank"
            rel="noreferrer"
            className="inline-flex items-center gap-1 font-medium text-ava-700 underline underline-offset-2 hover:text-ava-900"
          >
            docs/MCP_SETUP.md
            <AdminIcon name="external" className="h-3.5 w-3.5" />
            <span className="sr-only">(abre em nova aba)</span>
          </a>
          .
        </Alert>
      </div>
    </Card>
  )
}

export default McpConnectCard
