import type { ReactNode } from 'react'
import { cx } from '../ui/cx'

interface WizardActionBarProps {
  /** Resumo à esquerda (lido pela região viva). */
  summary?: ReactNode
  /** Largura do conteúdo, alinhada com a coluna da etapa. */
  width?: 'narrow' | 'wide'
  children: ReactNode
}

/** Barra de ações fixa no rodapé do wizard (feature 036): resumo à esquerda e botões à direita. */
const WizardActionBar = ({ summary, width = 'narrow', children }: WizardActionBarProps) => (
  <div className="sticky bottom-0 z-20 border-t border-gray-200 bg-white/95 backdrop-blur">
    <div
      className={cx(
        'mx-auto flex flex-wrap items-center gap-3 px-4 py-3 sm:px-6',
        width === 'wide' ? 'max-w-6xl' : 'max-w-[620px] justify-end',
      )}
    >
      {summary !== undefined && (
        <p className="m-0 min-w-0 flex-1 text-[13.5px] text-ink-2 max-sm:basis-full" aria-live="polite">
          {summary}
        </p>
      )}
      {children}
    </div>
  </div>
)

export default WizardActionBar
