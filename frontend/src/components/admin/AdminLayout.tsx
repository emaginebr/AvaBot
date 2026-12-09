import { useEffect, useRef, useState } from 'react'
import { Navigate, Outlet, useLocation } from 'react-router-dom'
import AdminNavbar from './AdminNavbar'
import AdminSidebar from './AdminSidebar'
import AdminFooter from './layout/AdminFooter'
import EnvironmentBadge from '../EnvironmentBadge'
import AdminAgentChat from './layout/AdminAgentChat'
import FrozenPlanBanner from './plans/FrozenPlanBanner'
import FocusLayout from './onboarding/FocusLayout'
import { CHECKOUT_PARAM_ORIGIN, CHECKOUT_PATH } from './payments/checkout/checkoutParams'
import { useAgentStore } from '../../stores/useAgentStore'

const SIDEBAR_ID = 'admin-sidebar'
/** Feature 036: wizard do primeiro agente. */
const FIRST_AGENT_PATH = '/admin/comecar'
/** Única página do painel que uma conta sem agente ainda abre (research R5). */
const NO_AGENT_ALLOWED_PATHS = ['/admin/account']

/**
 * Casca de todas as páginas admin: sidebar azul-escura (drawer abaixo de lg), cabeçalho,
 * conteúdo e rodapé. Usa as fontes do painel (Geist/Bricolage) só aqui dentro.
 *
 * Feature 036: carrega a lista de agentes ao abrir o painel; vazia, leva ao wizard
 * `/admin/comecar` (exceto em "Minha conta"). O checkout com `origem=primeiro-agente` (etapa 3 do
 * wizard) usa o layout em foco, sem o menu lateral.
 */
const AdminLayout = () => {
  const location = useLocation()
  const menuButtonRef = useRef<HTMLButtonElement>(null)
  const agentId = useAgentStore((state) => state.selectedAgent?.agentId ?? null)
  const hasAgent = agentId != null
  const agentCount = useAgentStore((state) => state.agents.length)
  const agentsError = useAgentStore((state) => state.error)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [agentsChecked, setAgentsChecked] = useState(false)

  useEffect(() => {
    let alive = true
    loadAgents().finally(() => {
      if (alive) setAgentsChecked(true)
    })
    return () => {
      alive = false
    }
  }, [loadAgents])

  // O drawer fica aberto só na rota em que foi aberto: navegar o fecha sem efeito extra.
  const [openAt, setOpenAt] = useState<string | null>(null)
  const sidebarOpen = openAt === location.pathname
  const closeSidebar = () => setOpenAt(null)
  const toggleSidebar = () => setOpenAt(sidebarOpen ? null : location.pathname)

  // Esc fecha o drawer e devolve o foco ao botão do menu; a página atrás não rola.
  useEffect(() => {
    if (!sidebarOpen) return
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'Escape' || e.defaultPrevented) return
      setOpenAt(null)
      menuButtonRef.current?.focus()
    }
    const previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    window.addEventListener('keydown', onKeyDown)
    return () => {
      document.body.style.overflow = previousOverflow
      window.removeEventListener('keydown', onKeyDown)
    }
  }, [sidebarOpen])

  // Troca de página volta ao topo; âncoras (#id de uma seção) rolam até a seção.
  useEffect(() => {
    if (location.hash) {
      const target = document.getElementById(decodeURIComponent(location.hash.slice(1)))
      if (target) {
        const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches
        target.scrollIntoView({ behavior: reduce ? 'auto' : 'smooth', block: 'start' })
        return
      }
    }
    window.scrollTo(0, 0)
  }, [location.pathname, location.hash])

  // Conta sem agente: o painel leva ao wizard (só depois da lista carregar sem erro).
  if (agentsChecked && !agentsError && agentCount === 0 && !NO_AGENT_ALLOWED_PATHS.includes(location.pathname)) {
    return <Navigate to={FIRST_AGENT_PATH} replace />
  }

  // Etapa 3 do wizard: o checkout atual, dentro do layout em foco.
  if (location.pathname === CHECKOUT_PATH && new URLSearchParams(location.search).get(CHECKOUT_PARAM_ORIGIN) === 'primeiro-agente') {
    return (
      <>
        <EnvironmentBadge />
        <FocusLayout current={3} done={[1, 2]}>
          <main id="conteudo" tabIndex={-1} className="flex-1 bg-white px-4 pt-6 pb-10 outline-none sm:px-6 md:pt-8">
            <div className="mx-auto w-full max-w-6xl">
              <Outlet />
            </div>
          </main>
        </FocusLayout>
      </>
    )
  }

  return (
    <>
      <EnvironmentBadge />
      <div className="min-h-dvh bg-white font-ui text-ink antialiased lg:grid lg:grid-cols-[224px_minmax(0,1fr)]">
        <a
          href="#conteudo"
          className="sr-only focus:not-sr-only focus:fixed focus:top-3 focus:left-3 focus:z-50 focus:rounded-lg focus:bg-white focus:px-3 focus:py-2 focus:text-sm focus:font-medium focus:text-ava-700 focus:shadow-lg"
        >
          Pular para o conteúdo
        </a>

        {sidebarOpen && (
          <div aria-hidden="true" className="fixed inset-0 z-30 bg-[rgb(15_20_48/0.45)] lg:hidden" onClick={closeSidebar} />
        )}

        <AdminSidebar id={SIDEBAR_ID} open={sidebarOpen} onNavigate={closeSidebar} />

        <div className="flex min-h-dvh min-w-0 flex-col">
          <AdminNavbar
            onToggleSidebar={toggleSidebar}
            sidebarOpen={sidebarOpen}
            sidebarId={SIDEBAR_ID}
            menuButtonRef={menuButtonRef}
          />

          {/* Feature 033: plano vencido sem pagamento, em todas as páginas do agente. */}
          {agentId != null && <FrozenPlanBanner key={agentId} agentId={agentId} />}

          <main id="conteudo" tabIndex={-1} className={`flex-1 px-4 pt-6 outline-none sm:px-8 lg:pt-8 ${hasAgent ? 'pb-28 sm:pb-56' : 'pb-12'}`}>
            <div className="w-full max-w-[1440px]">
              <Outlet />
            </div>
          </main>

          <AdminFooter />
        </div>
      </div>

      {/* Chat do agente selecionado, em todas as páginas do painel. */}
      <AdminAgentChat />
    </>
  )
}

export default AdminLayout
