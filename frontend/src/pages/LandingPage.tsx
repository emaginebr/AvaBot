import { useEffect } from 'react'
import { Link, useLocation } from 'react-router-dom'
import ChatWidget from '../components/chat/ChatWidget'
import AvatarBubble from '../components/chat/AvatarBubble'
import AgentCustomization from '../components/landing/AgentCustomization'
import ChannelsShowcase from '../components/landing/ChannelsShowcase'
import FeaturesSection from '../components/landing/FeaturesSection'
import PricingSection from '../components/landing/PricingSection'

const FOCUS = 'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600'

const LogoIcon = ({ className }: { className: string }) => (
  <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="currentColor" className={className} aria-hidden="true">
    <path d="M4.913 2.658c2.075-.27 4.19-.408 6.337-.408 2.147 0 4.262.139 6.337.408 1.922.25 3.291 1.861 3.405 3.727a4.403 4.403 0 00-1.032-.211 50.89 50.89 0 00-8.42 0c-2.358.196-4.04 2.19-4.04 4.434v4.286a4.47 4.47 0 002.433 3.984L7.28 21.53A.75.75 0 016 21v-4.03a48.527 48.527 0 01-1.087-.128C2.905 16.58 1.5 14.833 1.5 12.862V6.638c0-1.97 1.405-3.718 3.413-3.979z" />
    <path d="M15.75 7.5c-1.376 0-2.739.057-4.086.169C10.124 7.797 9 9.103 9 10.609v4.285c0 1.507 1.128 2.814 2.67 2.94 1.243.102 2.5.157 3.768.165l2.782 2.781a.75.75 0 001.28-.53v-2.39l.33-.026c1.542-.125 2.67-1.433 2.67-2.94v-4.286c0-1.505-1.125-2.811-2.664-2.94A49.392 49.392 0 0015.75 7.5z" />
  </svg>
)

const CheckIcon = ({ className }: { className: string }) => (
  <svg viewBox="0 0 20 20" fill="currentColor" className={className} aria-hidden="true">
    <path fillRule="evenodd" d="M16.704 4.153a.75.75 0 01.143 1.052l-8 10.5a.75.75 0 01-1.127.075l-4.5-4.5a.75.75 0 011.06-1.06l3.894 3.893 7.48-9.817a.75.75 0 011.05-.143z" clipRule="evenodd" />
  </svg>
)

const ArrowIcon = ({ className }: { className: string }) => (
  <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" fill="currentColor" className={className} aria-hidden="true">
    <path fillRule="evenodd" d="M3 10a.75.75 0 01.75-.75h10.638L10.23 5.29a.75.75 0 111.04-1.08l5.5 5.25a.75.75 0 010 1.08l-5.5 5.25a.75.75 0 11-1.04-1.08l4.158-3.96H3.75A.75.75 0 013 10z" clipRule="evenodd" />
  </svg>
)

/**
 * Página principal (feature 036, design/landing): abertura em uma tela, canais em abas, recursos
 * e personalização compactos, preços com os planos do catálogo e CTA final no rodapé.
 */
const LandingPage = () => {
  const base = import.meta.env.BASE_URL
  const { hash } = useLocation()

  // Vindo de outra tela com âncora ("Trocar" o plano no cadastro leva a /#precos).
  useEffect(() => {
    if (!hash) return
    document.getElementById(decodeURIComponent(hash.slice(1)))?.scrollIntoView({ block: 'start' })
  }, [hash])

  return (
    <div className="min-h-screen bg-white text-gray-900">
      <a
        href="#conteudo"
        className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-lg focus:bg-white focus:px-3 focus:py-2 focus:shadow-pop"
      >
        Pular para o conteúdo
      </a>

      {/* ─── Topo ─── */}
      <header className="sticky top-0 z-40 border-b border-gray-100 bg-white/85 backdrop-blur-lg">
        <nav aria-label="Principal" className="mx-auto flex h-16 max-w-6xl items-center gap-2 px-5 md:px-6">
          <Link to="/" aria-label="AvaBot, início" className={`mr-auto flex min-h-11 items-center gap-2.5 rounded-xl ${FOCUS}`}>
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-ava-600 text-white shadow-md shadow-ava-600/25">
              <LogoIcon className="h-5 w-5" />
            </span>
            <span className="text-xl font-bold tracking-tight text-gray-900 max-[359px]:sr-only">AvaBot</span>
          </Link>
          <a
            href="#recursos"
            className={`hidden min-h-11 items-center rounded-lg px-3 text-sm font-medium text-gray-600 hover:bg-gray-50 hover:text-gray-900 md:inline-flex ${FOCUS}`}
          >
            Recursos
          </a>
          <a
            href="#precos"
            className={`inline-flex min-h-11 items-center rounded-lg px-2 text-sm font-medium text-gray-600 hover:bg-gray-50 hover:text-gray-900 md:px-3 ${FOCUS}`}
          >
            Preços
          </a>
          <span aria-hidden="true" className="mx-1 hidden h-5 w-px bg-gray-200 md:block" />
          <Link
            to="/login"
            className={`inline-flex min-h-11 items-center rounded-lg px-2 text-sm font-medium whitespace-nowrap text-gray-600 hover:bg-gray-50 hover:text-gray-900 md:border md:border-gray-200 md:px-4 md:hover:border-ava-200 md:hover:bg-ava-50 md:hover:text-ava-700 ${FOCUS}`}
          >
            Entrar
          </Link>
          <Link
            to="/register"
            className={`inline-flex min-h-11 items-center rounded-lg bg-ava-600 px-3 text-sm font-semibold whitespace-nowrap text-white shadow-md shadow-ava-600/25 hover:bg-ava-700 md:px-4 ${FOCUS}`}
          >
            Criar conta
          </Link>
        </nav>
      </header>

      <main id="conteudo">
        {/* ─── Abertura ─── */}
        <section aria-labelledby="hero-titulo" className="relative overflow-hidden bg-white">
          <div aria-hidden="true" className="pointer-events-none absolute inset-0 overflow-hidden">
            <div className="absolute -top-40 -right-40 h-[520px] w-[520px] rounded-full bg-ava-100/70 blur-3xl" />
            <div className="absolute top-40 -left-32 h-[360px] w-[360px] rounded-full bg-ava-200/50 blur-3xl" />
            <div
              className="absolute inset-0 opacity-[0.035]"
              style={{ backgroundImage: 'radial-gradient(circle at 1px 1px, #1f45f1 1px, transparent 0)', backgroundSize: '32px 32px' }}
            />
            <div className="absolute bottom-0 left-1/2 h-px w-[80%] -translate-x-1/2 bg-gradient-to-r from-transparent via-gray-200 to-transparent" />
          </div>

          <div className="relative mx-auto grid max-w-6xl items-center gap-6 px-5 py-8 md:grid-cols-[1.15fr_1fr] md:gap-8 md:px-6 md:py-8">
            <div className="text-center md:text-left">
              <p className="mb-4 inline-flex items-center gap-2 rounded-full border border-ava-200 bg-ava-50 px-3.5 py-1 text-[13px] font-medium text-ava-700">
                <span className="relative flex h-2 w-2">
                  <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-ava-400 opacity-75 motion-reduce:hidden" />
                  <span className="relative inline-flex h-2 w-2 rounded-full bg-ava-500" />
                </span>
                Plataforma de agentes inteligentes
              </p>
              <h1 id="hero-titulo" className="font-display text-[42px] leading-[1.04] tracking-tight text-gray-900 md:text-[52px] lg:text-[56px]">
                Converse com seus
                <span className="relative mx-2 inline-block text-ava-600">
                  clientes
                  <svg aria-hidden="true" className="absolute -bottom-1 left-0 w-full" viewBox="0 0 200 12" fill="none">
                    <path d="M2 8.5C50 2.5 150 2.5 198 8.5" stroke="currentColor" strokeWidth="3" strokeLinecap="round" />
                  </svg>
                </span>
                usando IA
              </h1>
              <p className="mx-auto mt-4 max-w-xl text-base leading-relaxed text-gray-500 md:mx-0 md:text-lg">
                Agentes de IA que entendem o seu negócio e atendem em tempo real no site, no WhatsApp e no Telegram.
              </p>
              <div className="mt-6 lg:flex lg:items-center lg:gap-5">
                <div className="grid grid-cols-[1.35fr_1fr] gap-2.5 sm:flex sm:justify-center md:justify-start">
                  <Link
                    to="/register"
                    className={`inline-flex min-h-12 items-center justify-center gap-2 rounded-xl bg-ava-600 px-4 text-sm font-semibold whitespace-nowrap text-white shadow-lg shadow-ava-600/25 hover:bg-ava-700 sm:px-7 ${FOCUS}`}
                  >
                    Criar conta grátis <ArrowIcon className="h-4 w-4 max-[379px]:hidden" />
                  </Link>
                  <a
                    href="#precos"
                    className={`inline-flex min-h-12 items-center justify-center rounded-xl border border-gray-200 bg-white px-4 text-sm font-semibold whitespace-nowrap text-gray-700 hover:border-gray-300 hover:bg-gray-50 sm:px-7 ${FOCUS}`}
                  >
                    Ver preços
                  </a>
                </div>
                <p className="mt-4 flex flex-wrap items-center justify-center gap-x-4 gap-y-1 text-[13px] text-gray-500 md:justify-start lg:mt-0 lg:flex-col lg:items-start lg:gap-y-0.5">
                  <span className="inline-flex items-center gap-1.5">
                    <CheckIcon className="h-3.5 w-3.5 text-ok" />
                    Comece no Gratuito
                  </span>
                  <span className="inline-flex items-center gap-1.5">
                    <CheckIcon className="h-3.5 w-3.5 text-ok" />
                    Sem cartão para começar
                  </span>
                </p>
              </div>
            </div>

            {/* Desktop: retrato reduzido. Celular: só o cartão de mensagem. */}
            <div className="relative mx-auto w-full max-w-[300px]">
              <div aria-hidden="true" className="absolute inset-0 -z-10 hidden items-center justify-center md:flex">
                <div className="h-[320px] w-[320px] rounded-full bg-gradient-to-br from-ava-300/50 via-ava-500/30 to-ava-700/20 blur-3xl" />
              </div>
              <img
                src={`${base}ava-inicial.png`}
                alt="Ava, atendente de IA"
                width={300}
                height={300}
                className="relative hidden w-full md:block"
                style={{
                  WebkitMaskImage: 'linear-gradient(to top, transparent 0%, rgba(0,0,0,0.2) 12%, #000 40%)',
                  maskImage: 'linear-gradient(to top, transparent 0%, rgba(0,0,0,0.2) 12%, #000 40%)',
                }}
              />
              <div className="absolute top-6 left-0 hidden items-center gap-2 rounded-full border border-gray-100 bg-white px-3 py-1.5 shadow-lg md:flex">
                <span className="h-2.5 w-2.5 rounded-full bg-green-500" />
                <span className="text-xs font-medium text-gray-700">Online agora</span>
              </div>
              <div className="flex items-start gap-3 rounded-2xl rounded-bl-md border border-gray-100 bg-white p-3 text-left shadow-xl md:absolute md:top-1/2 md:-left-8 md:max-w-[230px] md:-translate-y-1/2">
                <img src={`${base}ava-foto.png`} alt="" className="h-9 w-9 flex-none rounded-full md:hidden" />
                <div>
                  <p className="mb-0.5 flex items-center gap-1.5 text-[11px] font-medium text-ava-600">
                    <CheckIcon className="h-3 w-3" />
                    Ava respondeu
                  </p>
                  <p className="text-[13px] leading-snug text-gray-600 md:text-xs">Oi! Posso te ajudar a escolher o plano ideal ✨</p>
                </div>
              </div>
              <div className="absolute -right-4 bottom-10 hidden rounded-2xl border border-gray-100 bg-white px-3.5 py-2 shadow-xl md:block">
                <p className="text-[10px] font-medium tracking-wide text-gray-400 uppercase">Respostas/dia</p>
                <p className="font-display text-xl text-ava-700">+2.4k</p>
              </div>
            </div>
          </div>
        </section>

        <ChannelsShowcase />
        <FeaturesSection />
        <AgentCustomization />
        <PricingSection />
      </main>

      {/* ─── CTA final + rodapé ─── */}
      <footer
        aria-labelledby="cta-titulo"
        className="relative overflow-hidden bg-ava-950 bg-linear-to-br from-ava-950 via-[#161f66] to-ava-900 text-white"
      >
        <div aria-hidden="true" className="pointer-events-none absolute -top-28 -right-20 h-72 w-72 rounded-full bg-ava-600/45 blur-[80px]" />
        <div className="relative mx-auto max-w-6xl px-5 pt-8 pb-5 md:px-6">
          <div className="flex flex-col items-start gap-5 md:flex-row md:items-center md:justify-between">
            <div>
              <h2 id="cta-titulo" className="font-display text-[28px] leading-[1.1] md:text-4xl">
                Seu agente no ar ainda hoje
              </h2>
              <p className="mt-1.5 text-[15px] text-white/75">Crie a conta, confirme o e-mail e monte o primeiro agente em minutos.</p>
            </div>
            <div className="flex w-full gap-3 md:w-auto">
              <Link
                to="/register"
                className="inline-flex min-h-12 flex-1 items-center justify-center gap-2 rounded-xl bg-white px-6 text-sm font-semibold text-ava-800 hover:bg-ava-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-300 md:flex-none"
              >
                Criar conta grátis <ArrowIcon className="h-4 w-4" />
              </Link>
              <Link
                to="/login"
                className="inline-flex min-h-12 items-center justify-center rounded-xl border border-white/25 px-5 text-sm font-semibold text-white hover:bg-white/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-300"
              >
                Entrar
              </Link>
            </div>
          </div>
          <div className="mt-6 flex flex-col gap-2 border-t border-white/12 pt-4 text-[13px] text-white/70 md:flex-row md:items-center md:justify-between">
            <div className="flex items-center gap-2">
              <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-ava-600 text-white">
                <LogoIcon className="h-3.5 w-3.5" />
              </span>
              <span className="font-medium text-white">AvaBot</span>
              <span className="ml-1">© {new Date().getFullYear()}. Todos os direitos reservados.</span>
            </div>
            <p>
              Desenvolvido por{' '}
              <a
                href="https://emagine.com.br"
                target="_blank"
                rel="noopener noreferrer"
                className="font-semibold text-ava-200 underline-offset-2 hover:text-white hover:underline"
              >
                Emagine
              </a>
            </p>
          </div>
        </div>
      </footer>

      <ChatWidget
        slug="ava"
        greeting="Oi, eu sou a Ava. Em que posso ajudar?"
        agentAvatar={`${base}ava-foto.png`}
        renderBubble={(props) => (
          <AvatarBubble
            message={props.message}
            onClick={props.onClick}
            isOpen={props.isOpen}
            color={props.color}
            avatarSrc={`${base}ava-image.png`}
          />
        )}
      />
    </div>
  )
}

export default LandingPage
