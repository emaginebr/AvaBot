import { createRoot } from 'react-dom/client'
import ChatWidget from '../components/chat/ChatWidget'
import { setApiUrl } from '../Services/AgentService'
import { setWsUrl } from '../hooks/useChatWidget'
import widgetStyles from './widget.css?inline'

/**
 * Feature 039: `document.currentScript` só existe enquanto o script roda de forma síncrona. O bundle
 * é um IIFE, então este topo de módulo roda nesse momento; a referência fica guardada antes de
 * qualquer espera (DOMContentLoaded).
 */
const CURRENT_SCRIPT: HTMLScriptElement | null =
  document.currentScript instanceof HTMLScriptElement ? document.currentScript : null

const HOST_ID = 'avabot-widget-host'
const FONTS_ID = 'avabot-fonts'

/**
 * Código antigo (`window.Avabot.init({...})`): só `slug`, `apiUrl` e `wsUrl` valem. A aparência
 * (`greeting`, `color`, `agentAvatar`, `avatarImage`) vem do painel e os campos são ignorados.
 */
interface AvabotInitOptions {
  slug: string
  apiUrl?: string
  wsUrl?: string
  /** @deprecated Ignorado: a mensagem do balão vem do painel (feature 039). */
  greeting?: string
  /** @deprecated Ignorado: a cor vem do painel (feature 039). */
  color?: string
  /** @deprecated Ignorado: a imagem vem do painel (feature 039). */
  agentAvatar?: string
  /** @deprecated Ignorado: a imagem e o estilo do avatar vêm do painel (feature 039). */
  avatarImage?: string
}

interface AvabotApi {
  init: (options: AvabotInitOptions) => void
  destroy: () => void
}

let destroyFn: (() => void) | null = null

function init(options: AvabotInitOptions) {
  // Uma instância por página: vale também para outra cópia do script (código colado duas vezes,
  // ou código novo junto com o antigo).
  if (destroyFn || document.getElementById(HOST_ID)) {
    console.warn('[Avabot] Widget já inicializado. Chame Avabot.destroy() antes de reinicializar.')
    return
  }

  const slug = options?.slug?.trim()
  if (!slug) {
    console.warn('[Avabot] Informe o agente (data-agent no script ou slug no init).')
    return
  }

  const {
    // Padrão: a API do ambiente em que o widget foi construído (homologação ou produção).
    apiUrl = import.meta.env.VITE_API_URL || 'https://avabot.net/api',
    wsUrl = import.meta.env.VITE_WS_URL || 'wss://avabot.net/api',
  } = options

  setApiUrl(apiUrl)
  setWsUrl(wsUrl)

  // Host element
  const host = document.createElement('div')
  host.id = HOST_ID
  host.style.cssText = 'position:fixed;z-index:2147483647;pointer-events:none;inset:0;'
  document.body.appendChild(host)

  // Shadow DOM
  const shadow = host.attachShadow({ mode: 'open' })

  // Inject compiled Tailwind CSS
  const styleEl = document.createElement('style')
  styleEl.textContent = widgetStyles
  shadow.appendChild(styleEl)

  // Google Fonts (must be in light DOM for font loading)
  if (!document.getElementById(FONTS_ID)) {
    const link = document.createElement('link')
    link.id = FONTS_ID
    link.rel = 'stylesheet'
    link.href = 'https://fonts.googleapis.com/css2?family=DM+Sans:ital,opsz,wght@0,9..40,400;0,9..40,500;0,9..40,600;0,9..40,700;1,9..40,400&family=Instrument+Serif:ital@0;1&display=swap'
    document.head.appendChild(link)
  }

  // Mount point inside shadow (as variáveis de cor do agente ficam na raiz do ChatWidget, aqui dentro)
  const mountPoint = document.createElement('div')
  mountPoint.style.cssText = 'pointer-events:auto;font-family:DM Sans,system-ui,sans-serif;'
  shadow.appendChild(mountPoint)

  // Render: cor, mensagem, imagem, estilo do avatar e "×" vêm do chat-config do agente.
  const root = createRoot(mountPoint)
  root.render(<ChatWidget slug={slug} />)

  destroyFn = () => {
    root.unmount()
    host.remove()
    const fontLink = document.getElementById(FONTS_ID)
    if (fontLink) fontLink.remove()
    destroyFn = null
  }
}

function destroy() {
  if (destroyFn) {
    destroyFn()
    return
  }
  // Instância criada por outra cópia do script: libera a trava removendo o host.
  document.getElementById(HOST_ID)?.remove()
}

/** Script do código de instalação: o atual ou, sem ele, o primeiro `widget.js` com `data-agent`. */
function findInstallScript(): HTMLScriptElement | null {
  if (CURRENT_SCRIPT?.dataset.agent) return CURRENT_SCRIPT
  return document.querySelector<HTMLScriptElement>('script[data-agent][src*="widget.js"]')
}

/** Endereços da API derivados da origem do próprio `widget.js` (produção, homologação ou local). */
function endpointsFrom(src: string): { apiUrl: string; wsUrl: string } | null {
  try {
    const url = new URL(src, document.baseURI)
    const wsProtocol = url.protocol === 'https:' ? 'wss:' : 'ws:'
    return { apiUrl: `${url.origin}/api`, wsUrl: `${wsProtocol}//${url.host}/api` }
  } catch {
    return null
  }
}

// Outra cópia do script já definiu a API: reaproveita (uma trava só, `destroy` único).
const w = window as unknown as { Avabot?: AvabotApi }
const api: AvabotApi = w.Avabot ?? { init, destroy }
w.Avabot = api

// Inicialização automática: <script src=".../widget.js" data-agent="SLUG" async></script>
const installScript = findInstallScript()
const autoSlug = installScript?.dataset.agent?.trim()
if (installScript && autoSlug) {
  const endpoints = endpointsFrom(installScript.src)
  const start = () => api.init({ slug: autoSlug, ...(endpoints ?? {}) })
  if (document.body) {
    start()
  } else {
    document.addEventListener('DOMContentLoaded', start, { once: true })
  }
}
