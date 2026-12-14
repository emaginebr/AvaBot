import type { PlanFeature } from '../../../types/plan'
import type { AdminIconName } from '../AdminIcon'

export interface AdminNavItem {
  id: string
  label: string
  to: string
  icon: AdminIconName
  /** Itens que dependem do agente ativo ficam desabilitados sem agente selecionado. */
  requiresAgent: boolean
  /** Contador exibido ao lado do item (e no cabeçalho do grupo quando fechado). */
  badge?: 'whatsappPending'
  /** Recurso do plano (feature 028): sem ele, o item ganha um cadeado, mas continua clicável. */
  feature?: PlanFeature
}

export interface AdminNavGroup {
  id: string
  label: string
  items: AdminNavItem[]
}

/** Menu do painel: as mesmas rotas reais de App.tsx, organizadas nos grupos da proposta. */
export const ADMIN_NAV: AdminNavGroup[] = [
  {
    id: 'geral',
    label: 'Visão geral',
    items: [
      { id: 'painel', label: 'Painel', to: '/admin', icon: 'home', requiresAgent: false },
      { id: 'sessoes', label: 'Sessões', to: '/admin/sessions', icon: 'chat', requiresAgent: true },
    ],
  },
  {
    id: 'agentes',
    label: 'Agentes',
    items: [
      { id: 'agentes', label: 'Meus agentes', to: '/admin/agents', icon: 'bot', requiresAgent: false },
      { id: 'configuracoes', label: 'Configurações', to: '/admin/settings', icon: 'cog', requiresAgent: true },
      { id: 'aparencia', label: 'Aparência', to: '/admin/appearance', icon: 'image', requiresAgent: true },
      { id: 'seguranca', label: 'Segurança', to: '/admin/security', icon: 'shield', requiresAgent: true },
      { id: 'plano', label: 'Plano', to: '/admin/plan', icon: 'card', requiresAgent: true },
      { id: 'membros', label: 'Membros', to: '/admin/members', icon: 'user', requiresAgent: true },
    ],
  },
  {
    id: 'ai',
    label: 'AI',
    items: [
      { id: 'modelos-ia', label: 'Modelos de IA', to: '/admin/ai-models', icon: 'spark', requiresAgent: true },
      { id: 'tokens-ia', label: 'Tokens', to: '/admin/tokens', icon: 'database', requiresAgent: true },
      { id: 'teste', label: 'Teste do agente', to: '/admin/knowledge/test', icon: 'flask', requiresAgent: true },
    ],
  },
  {
    id: 'conhecimento',
    label: 'Conhecimento',
    items: [
      { id: 'arquivos', label: 'Arquivos', to: '/admin/knowledge/files', icon: 'file', requiresAgent: true },
      { id: 'busca', label: 'Busca na base', to: '/admin/knowledge/search', icon: 'search', requiresAgent: true },
    ],
  },
  {
    id: 'canais',
    label: 'Canais e integrações',
    items: [
      { id: 'telegram', label: 'Bot Telegram', to: '/admin/telegram', icon: 'send', requiresAgent: true, feature: 'telegram' },
      {
        id: 'whatsapp',
        label: 'WhatsApp',
        to: '/admin/whatsapp',
        icon: 'whatsapp',
        requiresAgent: true,
        badge: 'whatsappPending',
        feature: 'whatsapp',
      },
      { id: 'powerbi', label: 'Power BI', to: '/admin/powerbi', icon: 'chart', requiresAgent: true, feature: 'powerBI' },
      { id: 'mcp', label: 'MCP', to: '/admin/mcp', icon: 'key', requiresAgent: true, feature: 'mcp' },
    ],
  },
  {
    id: 'conta',
    label: 'Conta',
    items: [
      { id: 'conta', label: 'Minha conta', to: '/admin/account', icon: 'user', requiresAgent: false },
      { id: 'compras', label: 'Compras', to: '/admin/purchases', icon: 'card', requiresAgent: false },
    ],
  },
]

/** Indica se o item corresponde à rota atual. */
export const isNavItemActive = (item: AdminNavItem, pathname: string): boolean => {
  if (item.id === 'painel') return pathname === '/admin'
  return pathname === item.to || pathname.startsWith(`${item.to}/`)
}

export interface ActiveNav {
  group: AdminNavGroup
  item: AdminNavItem
}

export const findActiveNav = (pathname: string): ActiveNav | null => {
  for (const group of ADMIN_NAV) {
    const item = group.items.find((i) => isNavItemActive(i, pathname))
    if (item) return { group, item }
  }
  return null
}

export interface PageCrumbs {
  /** Trilha do cabeçalho, do grupo até a página atual. */
  trail: string[]
}

/** Trilha exibida no cabeçalho; inclui as subpáginas que não aparecem no menu. */
export const resolveCrumbs = (pathname: string): PageCrumbs => {
  const active = findActiveNav(pathname)
  if (!active) return { trail: ['Painel'] }

  const trail = [active.group.label, active.item.label]
  if (pathname === '/admin/agents/new') trail.push('Novo agente')
  else if (/^\/admin\/agents\/[^/]+\/edit$/.test(pathname)) trail.push('Editar agente')
  else {
    const session = pathname.match(/^\/admin\/sessions\/([^/]+)$/)
    if (session) trail.push(`Conversa #${session[1]}`)
  }
  return { trail }
}
