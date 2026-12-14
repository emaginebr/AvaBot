import { useCallback, useEffect, useRef, useState } from 'react'

interface WebSocketMessage {
  type: string
  [key: string]: unknown
}

interface UseWebSocketReturn {
  connected: boolean
  send: (data: WebSocketMessage) => void
  error: string | null
}

/** Código de fechamento do servidor quando outra aba assume a mesma conversa (feature 040). */
const CLOSE_REPLACED = 1008

/** Acrescenta o JWT como `access_token` (url-encoded) à URL do WebSocket. */
const withAccessToken = (url: string, accessToken: string | null | undefined): string =>
  accessToken ? `${url}${url.includes('?') ? '&' : '?'}access_token=${encodeURIComponent(accessToken)}` : url

const useWebSocket = (
  url: string | null,
  onMessage: (msg: WebSocketMessage) => void,
  /** JWT enviado em `access_token` (só o chat do painel usa); nunca aparece nos logs. */
  accessToken?: string | null,
): UseWebSocketReturn => {
  const wsRef = useRef<WebSocket | null>(null)
  const onMessageRef = useRef(onMessage)
  const [connected, setConnected] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Keep callback ref up to date without re-creating the WebSocket
  useEffect(() => {
    onMessageRef.current = onMessage
  }, [onMessage])

  useEffect(() => {
    if (!url) return

    const ws = new WebSocket(withAccessToken(url, accessToken))
    wsRef.current = ws

    // Só a URL sem o token vai para o console.
    console.log('[WebSocket] Conectando a', url.replace(/([?&]resumeToken=)[^&]*/, '$1***'), accessToken ? '(com access_token)' : '')
    ws.onopen = () => {
      console.log('[WebSocket] Conectado')
      setConnected(true)
    }
    ws.onclose = (event) => {
      console.warn('[WebSocket] Desconectado', { code: event.code, reason: event.reason, wasClean: event.wasClean })
      setConnected(false)
      // Feature 040: o servidor fecha com 1008 a conexão substituída por outra aba da mesma conversa.
      if (event.code === CLOSE_REPLACED) setError('Esta conversa foi aberta em outra aba.')
    }
    ws.onerror = () => {
      // O evento traz o WebSocket (e a URL com o token); não registrar o objeto.
      console.error('[WebSocket] Erro na conexao')
      setError('Erro na conexao WebSocket')
    }
    ws.onmessage = (event) => {
      try {
        const data = JSON.parse(event.data) as WebSocketMessage
        onMessageRef.current(data)
      } catch {
        console.error('[WebSocket] Mensagem invalida recebida:', event.data)
        setError('Mensagem invalida recebida')
      }
    }

    return () => {
      ws.close()
    }
  }, [url, accessToken])

  const send = useCallback((data: WebSocketMessage) => {
    if (wsRef.current?.readyState === WebSocket.OPEN) {
      wsRef.current.send(JSON.stringify(data))
    }
  }, [])

  return { connected, send, error }
}

export default useWebSocket
