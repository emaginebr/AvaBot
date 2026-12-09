import { savedCardBrandName } from './paymentFormat'

interface SavedCardLabelProps {
  card: { brand: string | null; last4: string }
}

/**
 * "Mastercard •••• 8275" (feature 034, design §2 e D9). Os pontos são decorativos: o leitor de tela
 * lê "Mastercard final 8275". O final não quebra sozinho na linha e usa números tabulares.
 */
const SavedCardLabel = ({ card }: SavedCardLabelProps) => (
  <>
    {savedCardBrandName(card.brand)} <span aria-hidden="true">••••</span>
    <span className="sr-only">final</span>
    {' '}
    <span className="font-ui-mono tabular-nums">{card.last4}</span>
  </>
)

export default SavedCardLabel
