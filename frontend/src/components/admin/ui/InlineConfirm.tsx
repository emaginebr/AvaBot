import { useEffect, useRef } from 'react'
import type { KeyboardEvent, ReactNode } from 'react'
import AdminIcon from '../AdminIcon'
import type { AdminIconName } from '../AdminIcon'
import Button from './Button'
import { cx } from './cx'

interface InlineConfirmProps {
  /** id da região (aria-controls do botão que abriu). */
  id: string
  title: string
  /** Mensagem ou `PlanChangeSummary`. */
  children: ReactNode
  confirmLabel: string
  cancelLabel?: string
  /** Botão de confirmação e borda. */
  tone?: 'primary' | 'danger'
  icon?: AdminIconName
  loading?: boolean
  onConfirm: () => void
  onCancel: () => void
  /** id do botão que abriu: recebe o foco de volta ao cancelar. */
  returnFocusId?: string
  className?: string
}

const prefersReducedMotion = () =>
  typeof window !== 'undefined' && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches

/**
 * Confirmação que expande no próprio cartão, no lugar de um diálogo modal (design/plan-wizard
 * §6.3). Não prende o foco: o título recebe o foco ao abrir, Escape cancela e o foco volta ao botão
 * que abriu.
 */
const InlineConfirm = ({
  id,
  title,
  children,
  confirmLabel,
  cancelLabel = 'Voltar',
  tone = 'primary',
  icon,
  loading = false,
  onConfirm,
  onCancel,
  returnFocusId,
  className,
}: InlineConfirmProps) => {
  const titleRef = useRef<HTMLHeadingElement>(null)
  const regionRef = useRef<HTMLDivElement>(null)
  const titleId = `${id}-titulo`
  const danger = tone === 'danger'

  useEffect(() => {
    titleRef.current?.focus({ preventScroll: true })
    regionRef.current?.scrollIntoView({ block: 'nearest', behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
  }, [])

  const cancel = () => {
    if (loading) return
    onCancel()
    if (returnFocusId) {
      // O botão que abriu volta a aparecer depois do próximo render.
      requestAnimationFrame(() => document.getElementById(returnFocusId)?.focus())
    }
  }

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'Escape') {
      event.stopPropagation()
      cancel()
    }
  }

  return (
    <div
      ref={regionRef}
      id={id}
      role="region"
      aria-labelledby={titleId}
      onKeyDown={handleKeyDown}
      className={cx(
        'animate-modal-fade rounded-2xl border p-4 motion-reduce:animate-none md:p-5',
        danger ? 'border-err-line bg-err-bg/50' : 'border-ava-200 bg-ava-50/60',
        className,
      )}
    >
      <div className="flex items-center gap-3">
        {icon && (
          <span
            aria-hidden="true"
            className={cx(
              'grid h-[34px] w-[34px] flex-none place-items-center rounded-[10px]',
              danger ? 'bg-err-bg text-err' : 'bg-ava-50 text-ava-700',
            )}
          >
            <AdminIcon name={icon} className="h-[18px] w-[18px]" />
          </span>
        )}
        <h3
          ref={titleRef}
          id={titleId}
          tabIndex={-1}
          className="m-0 font-brand text-[15px] font-semibold [overflow-wrap:anywhere] text-ink outline-none"
        >
          {title}
        </h3>
      </div>
      <div className="mt-3 text-[13px] text-ink-2">{children}</div>
      <div className="mt-4 flex flex-wrap justify-end gap-2.5 max-md:flex-col-reverse max-md:[&>button]:w-full">
        <Button onClick={cancel} disabled={loading}>
          {cancelLabel}
        </Button>
        <Button variant={danger ? 'danger' : 'primary'} onClick={onConfirm} loading={loading}>
          {confirmLabel}
        </Button>
      </div>
    </div>
  )
}

export default InlineConfirm
