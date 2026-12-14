import { useEffect, useRef, useState } from 'react'
import MessageBubble from './MessageBubble'
import TypingIndicator from './TypingIndicator'
import ActionButtons from './ActionButtons'
import { onPrimaryOr, primaryOr } from '../../utils/widgetColor'

interface ChatMessage {
  role: 'user' | 'assistant'
  content: string
}

interface ChatWindowProps {
  messages: ChatMessage[]
  streaming: boolean
  onSendMessage: (content: string) => void
  agentName?: string
  agentAvatar?: string
  /** Cor explícita (chat do painel); sem ela, a do agente (`--ava-primary`, feature 039). */
  color?: string
  inputDisabled?: boolean
  showActionButtons?: boolean
  onActionSelect?: (optionText: string) => void
  /** Linha discreta com o que o agente está fazendo ("Consultando documentos…"); só o chat do painel usa. */
  activity?: string | null
}

/** Feature 040: tamanho máximo da pergunta (o servidor recusa acima disso) e quando o contador aparece. */
const MAX_QUESTION_CHARS = 2000
const COUNTER_FROM = 1800

const ChatWindow = ({ messages, streaming, onSendMessage, agentName, agentAvatar, color, inputDisabled, showActionButtons, onActionSelect, activity }: ChatWindowProps) => {
  const [input, setInput] = useState('')
  const primary = primaryOr(color)
  const onPrimary = onPrimaryOr(color)
  const messagesEndRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' })
  }, [messages, streaming, activity])

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!input.trim() || streaming) return
    onSendMessage(input.trim())
    setInput('')
  }

  return (
    <div className="flex flex-col h-full">
      <div className="flex-1 overflow-y-auto p-4">
        {messages.map((msg, i) => (
          <MessageBubble key={i} role={msg.role} content={msg.content} color={color} agentAvatar={agentAvatar} />
        ))}
        {activity ? (
          <p role="status" className="my-2 flex items-center gap-2 text-xs text-gray-500">
            <span
              aria-hidden="true"
              className="h-1.5 w-1.5 flex-none animate-pulse rounded-full motion-reduce:animate-none"
              style={{ backgroundColor: primary }}
            />
            {activity}
          </p>
        ) : (
          messages.length > 0 && messages[messages.length - 1].role === 'user' && <TypingIndicator name={agentName} />
        )}
        <div ref={messagesEndRef} />
      </div>

      {showActionButtons && onActionSelect && (
        <ActionButtons onSelect={onActionSelect} color={color} />
      )}

      <form onSubmit={handleSubmit} className="border-t p-4 flex gap-2 items-center">
        <input
          type="text"
          value={input}
          maxLength={MAX_QUESTION_CHARS}
          aria-describedby={input.length >= COUNTER_FROM ? 'chat-input-counter' : undefined}
          onChange={e => setInput(e.target.value)}
          placeholder={inputDisabled ? '' : 'Digite sua mensagem...'}
          disabled={streaming || inputDisabled}
          className="flex-1 px-3 py-2 border border-gray-300 rounded-md focus:outline-none focus:ring-2 disabled:opacity-50"
          style={{ '--tw-ring-color': primary } as React.CSSProperties}
        />
        {input.length >= COUNTER_FROM && (
          <span id="chat-input-counter" className="text-xs text-gray-500 tabular-nums" aria-live="polite">
            {input.length}/{MAX_QUESTION_CHARS}
          </span>
        )}
        <button
          type="submit"
          disabled={streaming || inputDisabled || !input.trim()}
          className="px-4 py-2 rounded-md disabled:opacity-50"
          style={{ backgroundColor: primary, color: onPrimary }}
        >
          Enviar
        </button>
      </form>
    </div>
  )
}

export default ChatWindow
