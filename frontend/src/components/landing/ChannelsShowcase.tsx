import { useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'
import TelegramDemo from './TelegramDemo'
import WhatsappDemo from './WhatsappDemo'

type Channel = 'wa' | 'tg'

const CHANNELS: { key: Channel; label: string; dot: string; selected: string }[] = [
  { key: 'wa', label: 'WhatsApp', dot: 'bg-[#25d366]', selected: 'aria-selected:bg-[#075e54]' },
  { key: 'tg', label: 'Telegram', dot: 'bg-[#2aabee]', selected: 'aria-selected:bg-ava-700' },
]

const ITEMS: Record<Channel, string[]> = {
  wa: [
    'WhatsApp API e grupos',
    'Respostas instantâneas e naturais',
    'Passa para um humano quando faz sentido',
    'Controle de quem pode usar a IA',
  ],
  tg: ['Configuração em 2 minutos com o BotFather', 'Histórico junto com o chat do site', 'Coleta leads sem formulário'],
}

const CheckIcon = () => (
  <svg viewBox="0 0 20 20" fill="currentColor" className="h-3 w-3" aria-hidden="true">
    <path
      fillRule="evenodd"
      d="M16.704 4.153a.75.75 0 01.143 1.052l-8 10.5a.75.75 0 01-1.127.075l-4.5-4.5a.75.75 0 011.06-1.06l3.894 3.893 7.48-9.817a.75.75 0 011.05-.143z"
      clipRule="evenodd"
    />
  </svg>
)

/**
 * Seção "Canais" da página principal (feature 036, design/landing): abas WhatsApp | Telegram
 * (padrão APG com ativação automática) e o demo do canal numa moldura compacta. O demo é
 * decorativo para leitores de tela; a lista ao lado descreve o canal. Trocar de aba remonta o
 * demo, então o roteiro recomeça.
 */
const ChannelsShowcase = () => {
  const [channel, setChannel] = useState<Channel>('wa')
  const tabRefs = useRef<Record<Channel, HTMLButtonElement | null>>({ wa: null, tg: null })

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    const index = CHANNELS.findIndex((c) => c.key === channel)
    let next = -1
    if (event.key === 'ArrowRight') next = (index + 1) % CHANNELS.length
    else if (event.key === 'ArrowLeft') next = (index - 1 + CHANNELS.length) % CHANNELS.length
    else if (event.key === 'Home') next = 0
    else if (event.key === 'End') next = CHANNELS.length - 1
    if (next < 0) return
    event.preventDefault()
    const key = CHANNELS[next].key
    setChannel(key)
    tabRefs.current[key]?.focus()
  }

  const isWa = channel === 'wa'

  return (
    <section id="canais" aria-labelledby="canais-titulo" className="border-t border-gray-100 bg-gradient-to-b from-gray-50/60 to-white">
      <div className="mx-auto grid max-w-6xl items-center gap-6 px-5 py-8 md:grid-cols-[1fr_minmax(0,340px)] md:gap-12 md:px-6 md:py-10 lg:grid-cols-[1fr_340px]">
        <div>
          <h2 id="canais-titulo" className="font-display text-[28px] leading-[1.08] tracking-tight text-gray-900 md:text-[44px]">
            A Ava atende onde seu cliente <em className="not-italic text-ava-600">já está</em>
          </h2>
          <p className="mt-3 max-w-xl text-base leading-relaxed text-gray-500 max-md:hidden">
            A mesma base de conhecimento e a mesma personalidade do chat do site, agora nos mensageiros, 24 horas por dia.
          </p>

          <div role="tablist" aria-label="Canal" className="mt-4 inline-flex rounded-xl border border-gray-200 bg-white p-[3px] md:mt-5">
            {CHANNELS.map((c) => {
              const selected = c.key === channel
              return (
                <button
                  key={c.key}
                  ref={(el) => {
                    tabRefs.current[c.key] = el
                  }}
                  type="button"
                  role="tab"
                  id={`tab-${c.key}`}
                  aria-selected={selected}
                  aria-controls="painel-canal"
                  tabIndex={selected ? 0 : -1}
                  onClick={() => setChannel(c.key)}
                  onKeyDown={handleKeyDown}
                  className={`inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-lg px-3.5 text-sm font-medium text-gray-600 hover:text-gray-900 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 aria-selected:text-white pointer-coarse:min-h-11 ${c.selected}`}
                >
                  <span aria-hidden="true" className={`h-2 w-2 rounded-full ${c.dot}`} />
                  {c.label}
                </button>
              )
            })}
          </div>

          <div
            role="tabpanel"
            id="painel-canal"
            aria-labelledby={`tab-${channel}`}
            tabIndex={0}
            className="mt-4 rounded-xl focus-visible:outline-2 focus-visible:outline-offset-4 focus-visible:outline-ava-600"
          >
            <ul className="grid gap-2.5 text-[15px] text-gray-600 sm:grid-cols-2 sm:gap-x-6">
              {ITEMS[channel].map((item) => (
                <li key={item} className="flex items-start gap-2.5">
                  <span
                    className={`mt-0.5 grid h-5 w-5 flex-none place-items-center rounded-full ${
                      isWa ? 'bg-[#25d366]/15 text-[#128c7e]' : 'bg-ava-100 text-ava-600'
                    }`}
                  >
                    <CheckIcon />
                  </span>
                  {item}
                </li>
              ))}
            </ul>
          </div>
        </div>

        <div aria-hidden="true" className="relative mx-auto w-full max-w-[340px]">
          <div
            className={`absolute -inset-6 -z-10 rounded-[3rem] bg-gradient-to-br blur-3xl ${
              isWa ? 'from-[#25d366]/20 via-[#128c7e]/15 to-transparent' : 'from-[#2aabee]/20 via-ava-200/30 to-transparent'
            }`}
          />
          {isWa ? <WhatsappDemo key="wa" variant="compact" /> : <TelegramDemo key="tg" variant="compact" />}
        </div>
      </div>
    </section>
  )
}

export default ChannelsShowcase
