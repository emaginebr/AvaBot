import { useState } from 'react'
import { toast } from 'sonner'
import { PaymentService } from '../../../Services/PaymentService'
import type { BoletoDisplayInfo } from '../../../types/payment'
import AdminIcon from '../AdminIcon'
import CopyField from '../ui/CopyField'
import { buttonClasses } from '../ui/buttonStyles'
import { copyWithToast } from './clipboard'
import { formatBrl, formatDateOnly } from './paymentFormat'

interface BoletoPanelProps {
  purchaseId: number
  boleto: BoletoDisplayInfo
  amount: number
  currency?: string
}

const DOWNLOAD_ERROR = 'Boleto indisponível no momento. Tente de novo em instantes.'

/**
 * Boleto gerado: linha digitável, PDF e vencimento (contracts/ui.md, etapa 4). O PDF vem da própria
 * API do AvaBot (feature 038) e é salvo como arquivo; nenhuma página externa é aberta.
 */
const BoletoPanel = ({ purchaseId, boleto, amount, currency = 'BRL' }: BoletoPanelProps) => {
  const [downloading, setDownloading] = useState(false)
  const line = boleto.identificationField

  const handleDownload = async () => {
    if (downloading) return
    setDownloading(true)
    try {
      const blob = await PaymentService.downloadBoleto(purchaseId)
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `boleto-${purchaseId}.pdf`
      document.body.appendChild(link)
      link.click()
      link.remove()
      // Revoga depois do clique: alguns navegadores cancelam o download se a URL some na hora.
      window.setTimeout(() => URL.revokeObjectURL(url), 1000)
    } catch (error) {
      toast.error(error instanceof Error && error.message ? error.message : DOWNLOAD_ERROR)
    } finally {
      setDownloading(false)
    }
  }

  return (
  <div className="flex flex-col gap-3.5">
    <div className="text-center">
      <p className="m-0 font-brand text-[22px] font-semibold tracking-[-0.01em] tabular-nums text-ink">{formatBrl(amount, currency)}</p>
      {boleto.dueDate && (
        <p className="m-0 mt-0.5 text-[12.5px] text-ink-3">
          Vence em <span className="font-ui-mono tabular-nums">{formatDateOnly(boleto.dueDate)}</span>
        </p>
      )}
    </div>

    {line && (
      <div className="flex flex-col gap-1.5">
        <span className="text-[13px] font-medium text-ink">Linha digitável</span>
        <CopyField
          value={line}
          ariaLabel="Copiar linha digitável"
          onCopy={() => copyWithToast(line, 'Linha digitável copiada')}
        />
      </div>
    )}

    {boleto.pdfAvailable && (
      <button
        type="button"
        onClick={() => void handleDownload()}
        disabled={downloading}
        aria-busy={downloading}
        className={buttonClasses('secondary', 'md', 'self-center')}
      >
        <AdminIcon name="file" />
        {downloading ? 'Baixando…' : 'Baixar boleto (PDF)'}
      </button>
    )}

    <p role="status" className="m-0 text-center text-[12.5px] text-ink-2">
      A compensação leva até 3 dias úteis. Esta tela atualiza sozinha quando o pagamento for confirmado.
    </p>
  </div>
  )
}

export default BoletoPanel
