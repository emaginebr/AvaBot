import { AVA_PRIMARY } from '../../utils/widgetColor'

interface TypingIndicatorProps {
  name?: string
}

/** Pontos na cor do agente (`--ava-primary`, feature 039), com o azul padrão como reserva. */
const DOT_DELAYS = ['0ms', '150ms', '300ms']

const TypingIndicator = ({ name }: TypingIndicatorProps) => (
  <div className="flex justify-start mb-3">
    <div className="bg-gray-100 px-3 py-2 rounded-lg rounded-bl-none flex items-center gap-2">
      <span className="text-xs text-gray-500 italic">{name ?? 'Assistente'} esta digitando</span>
      <div className="flex space-x-0.5">
        {DOT_DELAYS.map((delay) => (
          <div
            key={delay}
            className="w-1.5 h-1.5 rounded-full animate-bounce opacity-70"
            style={{ animationDelay: delay, backgroundColor: AVA_PRIMARY }}
          />
        ))}
      </div>
    </div>
  </div>
)

export default TypingIndicator
