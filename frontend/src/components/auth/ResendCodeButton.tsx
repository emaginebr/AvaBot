import { useNow } from '../../hooks/useMediaPreferences'
import { formatCountdown } from '../../lib/serverDate'
import { RefreshIcon } from './AuthIcons'

interface ResendCodeButtonProps {
  /** Quando o reenvio fica liberado (ms). Null = liberado agora. */
  availableAt: number | null
  sending: boolean
  onResend: () => void
}

/**
 * Bloco "Não chegou? Veja o spam." com o reenvio do código (feature 036). Até `availableAt`, o
 * botão fica desabilitado com a contagem ("Reenviar em 0:42"); a contagem não vai para uma região
 * viva, só o aviso de que o reenvio foi liberado.
 */
const ResendCodeButton = ({ availableAt, sending, onResend }: ResendCodeButtonProps) => {
  const now = useNow()
  const remaining = availableAt != null ? availableAt - now : 0
  const waiting = remaining > 0

  return (
    <div className="mt-4 flex flex-wrap items-center justify-between gap-2 rounded-xl bg-gray-50 px-3.5 py-2.5 text-[13px]">
      <span className="text-ink-2">Não chegou? Veja o spam.</span>
      {waiting ? (
        <button type="button" disabled className="inline-flex min-h-11 items-center gap-1.5 rounded-lg px-2 font-medium text-ink-3">
          <RefreshIcon className="h-3.5 w-3.5" />
          <span>
            Reenviar em <span className="font-ui-mono tabular-nums">{formatCountdown(remaining)}</span>
          </span>
        </button>
      ) : (
        <button
          type="button"
          onClick={onResend}
          disabled={sending}
          aria-busy={sending || undefined}
          className="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-lg px-2 font-semibold text-ava-700 hover:bg-ava-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 disabled:cursor-default disabled:opacity-60"
        >
          <RefreshIcon className={`h-3.5 w-3.5 ${sending ? 'motion-safe:animate-spin' : ''}`} />
          {sending ? 'Enviando…' : 'Reenviar código'}
        </button>
      )}
      <p className="sr-only" aria-live="polite">
        {waiting ? '' : 'Você já pode reenviar o código.'}
      </p>
    </div>
  )
}

export default ResendCodeButton
