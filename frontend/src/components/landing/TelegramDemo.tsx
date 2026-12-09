import { useScriptedChat } from './useScriptedChat'
import type { DemoMsg, ShownMsg } from './useScriptedChat'

const SCRIPT: DemoMsg[] = [
  { from: 'user', text: 'Oi! Vocês ainda têm vaga pro curso de inglês?', delay: 800 },
  { from: 'ava', text: 'Oi! 👋 Temos sim, turmas novas começam na próxima semana.', delay: 1400, typing: 1200 },
  { from: 'ava', text: 'Posso te passar os horários disponíveis. Qual seu nome?', delay: 900, typing: 900 },
  { from: 'user', text: 'Sou o Rodrigo', delay: 1200 },
  { from: 'ava', text: 'Prazer, Rodrigo! Temos turmas de manhã (8h), tarde (14h) e noite (19h30). Qual funciona melhor pra você?', delay: 1500, typing: 1500 },
  { from: 'user', text: 'À noite seria perfeito', delay: 1300 },
  { from: 'ava', text: 'Fechado! Me passa seu e-mail que já te envio a grade completa e o link pra matrícula. ✨', delay: 1200, typing: 1400 },
]

interface TelegramDemoProps {
  /**
   * `full`: seção com texto, lista e o "celular" (layout antigo). `compact` (feature 036): só o
   * "celular" numa moldura menor, para o quadro da seção "Canais" da página principal.
   */
  variant?: 'full' | 'compact'
}

const TelegramDemo = ({ variant = 'full' }: TelegramDemoProps) => {
  const { rootRef, scrollRef, messages, typing } = useScriptedChat(SCRIPT)
  const compact = variant === 'compact'

  const phone = (
    <div
      className={
        compact
          ? 'overflow-hidden rounded-[1.75rem] border-[6px] border-gray-900 bg-gray-900 shadow-2xl shadow-gray-900/20'
          : 'overflow-hidden rounded-[2.5rem] border-[10px] border-gray-900 bg-gray-900 shadow-2xl shadow-gray-900/20'
      }
    >
      {/* Notch */}
      {!compact && (
        <div className="relative flex h-6 items-center justify-center bg-gray-900">
          <div className="h-1.5 w-20 rounded-full bg-gray-700" />
        </div>
      )}

      {/* Telegram header */}
      <div className={`flex items-center gap-3 bg-gradient-to-b from-[#5aaee0] to-[#4d9dd1] px-4 text-white ${compact ? 'h-[52px]' : 'py-3'}`}>
        {!compact && (
          <span className="rounded-full p-0.5" aria-hidden="true">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" className="h-5 w-5">
              <path strokeLinecap="round" strokeLinejoin="round" d="M15 19l-7-7 7-7" />
            </svg>
          </span>
        )}
        <div className={`overflow-hidden rounded-full bg-white/20 ring-2 ring-white/30 ${compact ? 'h-8 w-8' : 'h-9 w-9'}`}>
          <img src={`${import.meta.env.BASE_URL}ava-foto.png`} alt="" className="h-full w-full object-cover" />
        </div>
        <div className="flex-1 leading-tight">
          <div className="text-sm font-semibold">Ava</div>
          <div className="flex items-center gap-1 text-[11px] text-white/80">
            <span className="h-1.5 w-1.5 rounded-full bg-green-400" />
            online
          </div>
        </div>
      </div>

      {/* Chat area with telegram pattern */}
      <div
        ref={scrollRef}
        className={`relative overflow-y-auto px-3 motion-safe:scroll-smooth ${compact ? 'h-[184px] py-3 scrollbar-none' : 'h-[420px] py-4'}`}
        style={{ background: 'linear-gradient(135deg, #e5ecf3 0%, #d8e3ed 100%)' }}
      >
        <div
          className="pointer-events-none absolute inset-0 opacity-[0.08]"
          style={{
            backgroundImage:
              "url(\"data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='40' height='40' viewBox='0 0 40 40'><circle cx='20' cy='20' r='1.2' fill='%23000'/></svg>\")",
          }}
        />

        <div className="relative flex flex-col gap-1.5">
          <div className="mx-auto mb-2 rounded-full bg-black/20 px-3 py-0.5 text-[11px] font-medium text-white backdrop-blur-sm">hoje</div>

          {messages.map((m, i) => (
            <Bubble key={i} msg={m} compact={compact} />
          ))}

          {typing && <TypingBubble side={typing} />}
        </div>
      </div>

      {/* Input bar */}
      <div className={`flex items-center gap-2 border-t border-gray-200 bg-white px-3 ${compact ? 'h-12' : 'py-2.5'}`}>
        {!compact && (
          <svg viewBox="0 0 24 24" fill="none" stroke="#9ca3af" strokeWidth="1.8" className="h-5 w-5" aria-hidden="true">
            <circle cx="12" cy="12" r="10" />
            <path strokeLinecap="round" d="M8 14s1.5 2 4 2 4-2 4-2M9 9h.01M15 9h.01" />
          </svg>
        )}
        <div className="flex-1 text-sm text-gray-400">Mensagem</div>
        <div className={`flex items-center justify-center rounded-full bg-[#2aabee] text-white ${compact ? 'h-8 w-8' : 'h-9 w-9'}`}>
          <svg viewBox="0 0 24 24" fill="currentColor" className="h-4 w-4" aria-hidden="true">
            <path d="M2 21l21-9L2 3v7l15 2-15 2v7z" />
          </svg>
        </div>
      </div>
    </div>
  )

  if (compact) {
    return <div ref={rootRef}>{phone}</div>
  }

  return (
    <section ref={rootRef} className="border-t border-gray-100 bg-gradient-to-b from-white to-gray-50/50">
      <div className="mx-auto max-w-6xl px-6 py-24 md:py-32">
        <div className="grid items-center gap-12 md:grid-cols-2 md:gap-16">
          {/* Copy */}
          <div>
            <div className="mb-4 inline-flex items-center gap-2 rounded-full border border-[#2aabee]/30 bg-[#2aabee]/10 px-3 py-1 text-xs font-medium text-[#1b92d1]">
              Integração com Telegram
            </div>
            <h2 className="font-display text-3xl leading-tight tracking-tight text-gray-900 md:text-5xl md:leading-[1.1]">
              Sua Ava também
              <em className="not-italic text-ava-600"> atende no Telegram</em>
            </h2>
            <p className="mt-6 text-lg leading-relaxed text-gray-500">
              Conecte um bot do Telegram em segundos. A mesma base de conhecimento, a mesma personalidade — agora no app que seus
              clientes já usam todo dia.
            </p>
            <ul className="mt-8 space-y-4">
              {[
                'Configuração em 2 minutos, só cole o token do BotFather',
                'Histórico unificado com o chat do site',
                'Coleta leads direto na conversa, sem formulários',
              ].map((item) => (
                <li key={item} className="flex items-start gap-3">
                  <span className="mt-0.5 flex h-5 w-5 flex-shrink-0 items-center justify-center rounded-full bg-ava-100 text-ava-600">
                    <svg viewBox="0 0 20 20" fill="currentColor" className="h-3 w-3" aria-hidden="true">
                      <path fillRule="evenodd" d="M16.704 4.153a.75.75 0 01.143 1.052l-8 10.5a.75.75 0 01-1.127.075l-4.5-4.5a.75.75 0 011.06-1.06l3.894 3.893 7.48-9.817a.75.75 0 011.05-.143z" clipRule="evenodd" />
                    </svg>
                  </span>
                  <span className="text-gray-600">{item}</span>
                </li>
              ))}
            </ul>
          </div>

          {/* Telegram mock */}
          <div className="relative mx-auto w-full max-w-sm">
            <div className="absolute -inset-8 -z-10 rounded-[3rem] bg-gradient-to-br from-[#2aabee]/20 via-ava-200/30 to-transparent blur-3xl" />
            {phone}
          </div>
        </div>
      </div>
    </section>
  )
}

const Bubble = ({ msg, compact }: { msg: ShownMsg; compact: boolean }) => {
  const isUser = msg.from === 'user'
  return (
    <div
      className={`flex w-full ${isUser ? 'justify-end' : 'justify-start'}`}
      style={{ animation: 'tg-pop 260ms cubic-bezier(0.2, 0.9, 0.3, 1.2) both' }}
    >
      <div
        className={`relative max-w-[78%] rounded-2xl px-3 py-1.5 leading-snug shadow-sm ${compact ? 'text-[13px]' : 'text-sm'} ${
          isUser ? 'rounded-br-md bg-[#effdde] text-gray-900' : 'rounded-bl-md bg-white text-gray-900'
        }`}
      >
        <div className="whitespace-pre-wrap pr-12">{msg.text}</div>
        <div className={`absolute right-2 bottom-1 flex items-center gap-0.5 text-[10px] ${isUser ? 'text-[#4fae4e]' : 'text-gray-400'}`}>
          <span>{msg.time}</span>
          {isUser && (
            <svg viewBox="0 0 16 11" fill="currentColor" className="h-2.5 w-3" aria-hidden="true">
              <path d="M11.071.653a.457.457 0 0 0-.304.135L6.121 5.8 3.808 3.393a.457.457 0 0 0-.652.643l2.643 2.75a.457.457 0 0 0 .652 0L11.375 1.43a.457.457 0 0 0-.304-.777z" />
              <path d="M15.071.653a.457.457 0 0 0-.304.135L9.121 6.8l-1.01-1.05a.457.457 0 0 0-.652.643l1.34 1.393a.457.457 0 0 0 .652 0L15.375 1.43a.457.457 0 0 0-.304-.777z" />
            </svg>
          )}
        </div>
      </div>
    </div>
  )
}

const TypingBubble = ({ side }: { side: 'user' | 'ava' }) => {
  const isUser = side === 'user'
  return (
    <div className={`flex w-full ${isUser ? 'justify-end' : 'justify-start'}`}>
      <div className={`rounded-2xl px-4 py-2.5 shadow-sm ${isUser ? 'rounded-br-md bg-[#effdde]' : 'rounded-bl-md bg-white'}`}>
        <div className="flex items-center gap-1">
          <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-gray-400 [animation-delay:-0.3s]" />
          <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-gray-400 [animation-delay:-0.15s]" />
          <span className="h-1.5 w-1.5 animate-bounce rounded-full bg-gray-400" />
        </div>
      </div>
    </div>
  )
}

export default TelegramDemo
