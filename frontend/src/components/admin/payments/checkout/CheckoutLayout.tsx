import type { ReactNode } from 'react'

interface CheckoutLayoutProps {
  /** Etapas (sem stepper na página "Trocar cartão"). */
  stepper?: ReactNode
  /** Resumo: `full` na coluna lateral (≥ lg) e `compact` acima do passo (< lg). */
  summary: { full: ReactNode; compact: ReactNode }
  /** O cartão do passo. */
  children: ReactNode
}

/**
 * Grade do checkout (design/plan-wizard §4.1 e §6.5): passo à esquerda e resumo fixo à direita no
 * desktop; no celular, o resumo recolhível vem antes do passo.
 */
const CheckoutLayout = ({ stepper, summary, children }: CheckoutLayoutProps) => (
  <>
    {stepper}
    <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,1fr)_340px]">
      <div className="min-w-0 lg:hidden">{summary.compact}</div>
      <div className="min-w-0">{children}</div>
      <div className="min-w-0 max-lg:hidden lg:sticky lg:top-6">{summary.full}</div>
    </div>
  </>
)

export default CheckoutLayout
