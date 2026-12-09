import { useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'

type Agent = {
  id: string
  name: string
  role: string
  short: string
  tone: string
  greeting: string
  color: string
  avatar: string | null
}

const AGENTS: Agent[] = [
  {
    id: 'ava',
    name: 'Ava',
    short: 'Atendimento',
    role: 'Atendimento e vendas',
    tone: 'Amigável, com emojis',
    greeting: 'Oi! 👋 Sou a Ava. Como posso te ajudar hoje?',
    color: '#1f45f1',
    avatar: 'ava-foto.png',
  },
  {
    id: 'biia',
    name: 'Biia',
    short: 'Suporte',
    role: 'Suporte técnico',
    tone: 'Direta e didática',
    greeting: 'Olá, eu sou a Biia. Em que posso ajudar?',
    color: '#a855f7',
    avatar: 'biia-foto.png',
  },
  {
    id: 'leo',
    name: 'Leo',
    short: 'Financeiro',
    role: 'Consultor financeiro',
    tone: 'Formal, sem gírias',
    greeting: 'Bom dia. Sou o Leo, pronto para te atender.',
    color: '#0f766e',
    avatar: null,
  },
]

const AnonIcon = ({ className }: { className: string }) => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" className={className} aria-hidden="true">
    <circle cx="12" cy="8" r="4" />
    <path d="M4 21a8 8 0 0 1 16 0" />
  </svg>
)

const Avatar = ({ agent, className, onBrand = false }: { agent: Agent; className: string; onBrand?: boolean }) =>
  agent.avatar ? (
    <img src={`${import.meta.env.BASE_URL}${agent.avatar}`} alt="" className={`${className} object-cover`} />
  ) : (
    <span className={`${className} grid place-items-center ${onBrand ? 'bg-white/20 text-white' : 'bg-teal-100 text-teal-700'}`}>
      <AnonIcon className="h-1/2 w-1/2" />
    </span>
  )

/** Seção "Personalização" da página principal, lado a lado e compacta (feature 036, design/landing). */
const AgentCustomization = () => {
  const [selectedId, setSelectedId] = useState(AGENTS[0].id)
  const radioRefs = useRef<Record<string, HTMLButtonElement | null>>({})
  const selected = AGENTS.find((a) => a.id === selectedId) ?? AGENTS[0]

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    const index = AGENTS.findIndex((a) => a.id === selectedId)
    let next = -1
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') next = (index + 1) % AGENTS.length
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') next = (index - 1 + AGENTS.length) % AGENTS.length
    if (next < 0) return
    event.preventDefault()
    const id = AGENTS[next].id
    setSelectedId(id)
    radioRefs.current[id]?.focus()
  }

  return (
    <section id="personalizacao" aria-labelledby="perso-titulo" className="border-t border-gray-100 bg-gradient-to-b from-white via-gray-50/60 to-white">
      <div className="mx-auto grid max-w-6xl items-center gap-6 px-5 py-8 md:grid-cols-2 md:gap-12 md:px-6 md:py-10">
        <div>
          <h2 id="perso-titulo" className="font-display text-[28px] leading-[1.08] tracking-tight text-gray-900 md:text-[40px]">
            Cada negócio tem uma <em className="not-italic text-ava-600">voz</em>. O seu agente também.
          </h2>
          <p className="mt-3 text-base leading-relaxed text-gray-500 max-md:hidden">Escolha o avatar, o tom da conversa e a cor da marca.</p>
          <div role="radiogroup" aria-label="Agente de exemplo" className="mt-4 grid grid-cols-3 gap-2 md:mt-5">
            {AGENTS.map((agent) => {
              const active = agent.id === selectedId
              return (
                <button
                  key={agent.id}
                  ref={(el) => {
                    radioRefs.current[agent.id] = el
                  }}
                  type="button"
                  role="radio"
                  aria-checked={active}
                  tabIndex={active ? 0 : -1}
                  onClick={() => setSelectedId(agent.id)}
                  onKeyDown={handleKeyDown}
                  style={active ? { outline: `2px solid ${agent.color}`, outlineOffset: '-2px' } : undefined}
                  className={`flex min-h-14 cursor-pointer items-center gap-2.5 rounded-xl border bg-white p-2 text-left focus-visible:ring-4 focus-visible:ring-ava-200 max-sm:flex-col max-sm:text-center ${
                    active ? 'border-transparent shadow-md' : 'border-gray-200 hover:border-gray-300'
                  }`}
                >
                  <Avatar agent={agent} className="h-9 w-9 flex-none rounded-lg" />
                  <span className="min-w-0">
                    <span className="block font-display text-lg leading-none text-gray-900">{agent.name}</span>
                    <span className="block truncate text-xs text-gray-500 max-sm:hidden">{agent.short}</span>
                  </span>
                </button>
              )
            })}
          </div>
        </div>

        <div className="relative">
          <div
            aria-hidden="true"
            className="absolute -inset-6 -z-10 rounded-3xl blur-3xl"
            style={{ background: `radial-gradient(circle at 50% 50%, ${selected.color}30, transparent 70%)` }}
          />
          <div className="overflow-hidden rounded-3xl border border-gray-200 bg-white shadow-2xl shadow-gray-900/10" aria-live="polite">
            <div
              className="flex items-center gap-3 px-5 py-3.5 text-white"
              style={{ background: `linear-gradient(135deg, ${selected.color} 0%, ${selected.color}cc 100%)` }}
            >
              <Avatar agent={selected} onBrand className="h-10 w-10 rounded-full ring-2 ring-white/40" />
              <div className="flex-1">
                <p className="font-display text-xl leading-none">{selected.name}</p>
                <p className="mt-1 flex items-center gap-1.5 text-xs text-white/85">
                  <span className="h-1.5 w-1.5 rounded-full bg-green-300" />
                  {selected.role}
                </p>
              </div>
            </div>
            <dl className="m-0 grid grid-cols-2 gap-3 p-4">
              <div>
                <dt className="mb-1 text-[11px] font-medium tracking-wide text-gray-500 uppercase">Tom de voz</dt>
                <dd className="m-0 rounded-xl border border-gray-200 bg-gray-50/50 px-3 py-2 text-sm text-gray-700">{selected.tone}</dd>
              </div>
              <div>
                <dt className="mb-1 text-[11px] font-medium tracking-wide text-gray-500 uppercase">Cor da marca</dt>
                <dd className="m-0 flex items-center gap-2 rounded-xl border border-gray-200 bg-gray-50/50 px-3 py-2 text-sm">
                  <span className="h-4 w-4 rounded-full" style={{ backgroundColor: selected.color }} />
                  <code className="font-ui-mono text-[13px] text-gray-700">{selected.color}</code>
                </dd>
              </div>
            </dl>
            <div className="flex items-start gap-3 border-t border-gray-100 bg-gray-50/70 px-4 py-3.5">
              <Avatar agent={selected} className="h-8 w-8 flex-none rounded-full" />
              <p
                key={selected.id}
                className="m-0 max-w-[85%] rounded-2xl rounded-tl-md px-4 py-2.5 text-sm text-white shadow-sm motion-reduce:animate-none!"
                style={{ backgroundColor: selected.color, animation: 'tg-pop 320ms cubic-bezier(0.2,0.9,0.3,1.2) both' }}
              >
                <span className="sr-only">Primeira mensagem: </span>
                {selected.greeting}
              </p>
            </div>
          </div>
        </div>
      </div>
    </section>
  )
}

export default AgentCustomization
