import { useCallback, useRef, useState } from 'react'
import useWebSocket from './useWebSocket'

interface ChatMessage {
  role: 'user' | 'assistant'
  content: string
}

interface UseChatOptions {
  /**
   * JWT enviado ao abrir o WebSocket em `access_token` (feature 029). Só o chat do painel usa;
   * o chat público, o widget e o ChatPage não passam nada.
   */
  accessToken?: string | null
}

interface UseChatReturn {
  messages: ChatMessage[]
  streaming: boolean
  ready: boolean
  error: string | null
  /** Função do agente em execução (`{ type: "function", status: "running" }`), ou null. */
  activeFunction: string | null
  /** Feature 040: a conversa não aceita mais perguntas (limite da conversa ou teto diário do atendimento). */
  blocked: boolean
  sendMessage: (content: string) => void
  loadHistoricalMessages: (historical: ChatMessage[]) => void
}

/** Feature 040: recusas que encerram o envio nesta conversa; as demais (ritmo, tamanho) só avisam. */
const BLOCKING_REFUSALS = new Set(['session_total', 'daily_cap', 'sessions_per_origin'])

const useChat = (wsUrl: string | null, options: UseChatOptions = {}): UseChatReturn => {
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [streaming, setStreaming] = useState(false)
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [activeFunction, setActiveFunction] = useState<string | null>(null)
  const [blocked, setBlocked] = useState(false)
  const streamBufferRef = useRef('')

  const handleMessage = useCallback((msg: { type: string; [key: string]: unknown }) => {
    console.log('[Chat] Recebido:', msg)
    switch (msg.type) {
      case 'ready':
        setReady(true)
        break
      case 'function':
        // A resposta está em andamento enquanto o agente executa funções.
        setStreaming(true)
        setActiveFunction(msg.status === 'running' && typeof msg.name === 'string' ? msg.name : null)
        break
      case 'chunk':
        setStreaming(true)
        setActiveFunction(null)
        streamBufferRef.current += msg.content as string
        {
          const buffered = streamBufferRef.current
          setMessages(prev => {
            const updated = [...prev]
            if (updated.length > 0 && updated[updated.length - 1].role === 'assistant') {
              updated[updated.length - 1] = { role: 'assistant', content: buffered }
            } else {
              updated.push({ role: 'assistant', content: buffered })
            }
            return updated
          })
        }
        break
      case 'done':
        setStreaming(false)
        setActiveFunction(null)
        streamBufferRef.current = ''
        break
      case 'refused':
        // Feature 040: pergunta recusada antes da IA (ritmo, tamanho, limite ou teto diário); a conexão continua.
        setError(typeof msg.message === 'string' && msg.message ? msg.message : 'Não foi possível enviar agora.')
        if (typeof msg.reason === 'string' && BLOCKING_REFUSALS.has(msg.reason)) setBlocked(true)
        setStreaming(false)
        setActiveFunction(null)
        streamBufferRef.current = ''
        break
      case 'error':
        // Mensagem do servidor (ex.: "O plano deste agente venceu em 08/01/2027. Pague para reativar.").
        setError(typeof msg.message === 'string' && msg.message ? msg.message : 'Não foi possível responder agora.')
        setStreaming(false)
        setActiveFunction(null)
        streamBufferRef.current = ''
        break
    }
  }, [])

  const { send, error: wsError } = useWebSocket(wsUrl, handleMessage, options.accessToken)


  const sendMessage = useCallback((content: string) => {
    if (!ready || streaming || blocked) return
    setError(null)
    console.log('[Chat] Enviado:', { type: 'message', length: content.length })
    setMessages(prev => [...prev, { role: 'user', content }])
    streamBufferRef.current = ''
    send({ type: 'message', content })
  }, [ready, streaming, blocked, send])

  const loadHistoricalMessages = useCallback((historical: ChatMessage[]) => {
    setMessages(historical)
  }, [])

  // Erro do servidor (evento "error") ou da conexão: derivado, sem efeito.
  return { messages, streaming, ready, error: error ?? wsError, activeFunction, blocked, sendMessage, loadHistoricalMessages }
}

export default useChat
