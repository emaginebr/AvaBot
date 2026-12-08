import type { PixDisplayInfo } from '../../../types/payment'
import CopyField from '../ui/CopyField'
import { cx } from '../ui/cx'
import { copyWithToast } from './clipboard'
import { formatBrl, formatDateTime } from './paymentFormat'

interface PixPanelProps {
  pix: PixDisplayInfo
  amount: number
  currency?: string
  /** `stack` (padrão): tudo centrado; `split`: QR à esquerda e o resto à direita a partir de md. */
  layout?: 'stack' | 'split'
}

const qrSource = (image: string) => (image.startsWith('data:') ? image : `data:image/png;base64,${image}`)

/** PIX gerado: QR Code, "copia e cola", valor e validade (contracts/ui.md, etapa 4). */
const PixPanel = ({ pix, amount, currency = 'BRL', layout = 'stack' }: PixPanelProps) => {
  const payload = pix.payload
  const split = layout === 'split' && Boolean(pix.qrCodeImage)
  return (
    <div
      className={cx(
        'flex flex-col items-center gap-3.5 text-center',
        split && 'md:grid md:grid-cols-[208px_minmax(0,1fr)] md:items-center md:gap-6 md:text-left',
      )}
    >
      {pix.qrCodeImage ? (
        <img
          src={qrSource(pix.qrCodeImage)}
          alt="QR Code do PIX"
          width={208}
          height={208}
          className="h-52 w-52 rounded-xl border border-gray-200 bg-white p-2 [image-rendering:pixelated]"
        />
      ) : null}

      <div className={cx('flex w-full min-w-0 flex-col items-center gap-3.5', split && 'md:items-stretch')}>
        <div>
          <p className="m-0 font-brand text-[22px] font-semibold tracking-[-0.01em] tabular-nums text-ink">{formatBrl(amount, currency)}</p>
          {pix.expiresAt && (
            <p className="m-0 mt-0.5 text-[12.5px] text-ink-3">
              Válido até <span className="font-ui-mono tabular-nums">{formatDateTime(pix.expiresAt)}</span>
            </p>
          )}
        </div>

        {payload && (
          <CopyField
            className="w-full text-left"
            value={payload}
            buttonLabel="Copiar código PIX"
            onCopy={() => copyWithToast(payload, 'Código copiado')}
          />
        )}

        <p role="status" className="m-0 text-[12.5px] text-ink-2">
          Assim que o pagamento for confirmado, esta tela atualiza sozinha.
        </p>
      </div>
    </div>
  )
}

export default PixPanel
