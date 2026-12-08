import type { BoletoDisplayInfo } from '../../../types/payment'
import AdminIcon from '../AdminIcon'
import CopyField from '../ui/CopyField'
import { buttonClasses } from '../ui/buttonStyles'
import { copyWithToast } from './clipboard'
import { formatBrl, formatDateOnly } from './paymentFormat'

interface BoletoPanelProps {
  boleto: BoletoDisplayInfo
  amount: number
  currency?: string
}

/**
 * Boleto gerado: linha digitável, PDF e vencimento (contracts/ui.md, etapa 4). O PDF é o único
 * link externo dos pagamentos; nenhuma página do Asaas é aberta.
 */
const BoletoPanel = ({ boleto, amount, currency = 'BRL' }: BoletoPanelProps) => {
  const line = boleto.identificationField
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

    {boleto.bankSlipUrl && (
      <a
        href={boleto.bankSlipUrl}
        target="_blank"
        rel="noopener noreferrer"
        className={buttonClasses('secondary', 'md', 'self-center')}
      >
        <AdminIcon name="file" />
        Baixar boleto (PDF)
      </a>
    )}

    <p role="status" className="m-0 text-center text-[12.5px] text-ink-2">
      A compensação leva até 3 dias úteis. Esta tela atualiza sozinha quando o pagamento for confirmado.
    </p>
  </div>
  )
}

export default BoletoPanel
