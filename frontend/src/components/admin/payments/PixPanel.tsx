import type { PixDisplayInfo } from '../../../types/payment'
import CopyField from '../ui/CopyField'
import { copyWithToast } from './clipboard'
import { formatBrl, formatDateTime } from './paymentFormat'

interface PixPanelProps {
  pix: PixDisplayInfo
  amount: number
  currency?: string
}

const qrSource = (image: string) => (image.startsWith('data:') ? image : `data:image/png;base64,${image}`)

/** PIX gerado: QR Code, "copia e cola", valor e validade (contracts/ui.md, etapa 4). */
const PixPanel = ({ pix, amount, currency = 'BRL' }: PixPanelProps) => {
  const payload = pix.payload
  return (
  <div className="flex flex-col items-center gap-3.5 text-center">
    {pix.qrCodeImage ? (
      <img
        src={qrSource(pix.qrCodeImage)}
        alt="QR Code do PIX"
        width={208}
        height={208}
        className="h-52 w-52 rounded-xl border border-gray-200 bg-white p-2 [image-rendering:pixelated]"
      />
    ) : null}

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
  )
}

export default PixPanel
