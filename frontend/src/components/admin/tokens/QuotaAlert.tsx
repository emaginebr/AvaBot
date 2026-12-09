import { Link } from 'react-router-dom'
import type { TokenQuotaInfo } from '../../../types/aiConfig'
import Alert from '../ui/Alert'

const LINK_CLASS = 'font-medium underline underline-offset-[3px] hover:no-underline'

/** Aviso de saldo baixo ou esgotado (chat do painel), com o caminho para comprar tokens. */
const QuotaAlert = ({ quota }: { quota: TokenQuotaInfo }) => {
  if (quota.status === 'exhausted')
    return (
      <Alert tone="err">
        Sem saldo: o agente não responde nos modelos da AvaBot. Compre tokens em{' '}
        <Link to="/admin/tokens" className={LINK_CLASS}>
          Tokens de IA
        </Link>
        .
      </Alert>
    )
  if (quota.status === 'low')
    return (
      <Alert tone="warn">
        Saldo baixo: menos de 10% dos tokens do plano. Veja em{' '}
        <Link to="/admin/tokens" className={LINK_CLASS}>
          Tokens de IA
        </Link>
        .
      </Alert>
    )
  return null
}

export default QuotaAlert
