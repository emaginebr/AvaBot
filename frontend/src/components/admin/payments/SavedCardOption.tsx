import type { ReactNode } from 'react'
import AdminIcon from '../AdminIcon'
import Button from '../ui/Button'
import SavedCardLabel from './SavedCardLabel'

interface SavedCardOptionProps {
  /** Cartão salvo (`SavedCardInfo`): só a bandeira e o final. */
  card: { brand: string | null; last4: string }
  /** "saved": o cartão salvo selecionado; "other": o formulário de outro cartão (`children`). */
  mode: 'saved' | 'other'
  /** "Usar outro cartão". */
  onUseOther: () => void
  /** "Usar o cartão salvo". */
  onUseSaved: () => void
  /** Durante o envio. */
  disabled?: boolean
  /** id da região do formulário (`aria-controls`). */
  controlsId: string
  /** id do campo "Número do cartão": recebe o foco ao abrir o formulário. */
  numberFieldId: string
  /** Nota e `CreditCardForm` do modo "outro cartão" (montados só nesse modo). */
  children: ReactNode
}

/** id do botão "Usar outro cartão" (recebe o foco ao voltar para o cartão salvo). */
const otherButtonIdOf = (controlsId: string) => `${controlsId}-usar-outro`

/** Foca um elemento depois do próximo render (o alvo ainda vai aparecer). */
const focusLater = (id: string) => requestAnimationFrame(() => document.getElementById(id)?.focus())

/**
 * Cartão salvo no checkout e na troca de cartão (feature 034, design §4). Há no máximo um cartão salvo:
 * ele aparece selecionado, e "Usar outro cartão" troca para o formulário. Sem formulário montado, os
 * dados do titular também somem (a etapa é pulada).
 */
const SavedCardOption = ({
  card,
  mode,
  onUseOther,
  onUseSaved,
  disabled = false,
  controlsId,
  numberFieldId,
  children,
}: SavedCardOptionProps) => {
  const otherId = otherButtonIdOf(controlsId)

  if (mode === 'other') {
    return (
      <>
        <div className="mb-3.5 flex flex-wrap items-center justify-between gap-2">
          <p className="m-0 text-[13.5px] font-semibold text-ink">Novo cartão</p>
          <Button
            variant="ghost"
            size="sm"
            icon="back"
            onClick={() => {
              onUseSaved()
              focusLater(otherId)
            }}
            disabled={disabled}
            aria-expanded={true}
            aria-controls={controlsId}
          >
            Usar o cartão salvo
          </Button>
        </div>
        <div id={controlsId}>{children}</div>
      </>
    )
  }

  return (
    <div className="flex flex-col">
      <div className="flex items-center gap-3 rounded-xl border border-ava-500 bg-ava-50 p-3.5 shadow-[inset_0_0_0_1px_var(--color-ava-500)]">
        <span aria-hidden="true" className="grid h-9 w-9 flex-none place-items-center rounded-[10px] bg-white text-ava-700">
          <AdminIcon name="card" className="h-[18px] w-[18px]" />
        </span>
        <span className="min-w-0 flex-1">
          <b className="block text-[13.5px] font-semibold text-ink">
            <SavedCardLabel card={card} />
          </b>
          <span className="mt-0.5 block text-[12.5px] text-ink-2">Cartão salvo na sua conta</span>
        </span>
        <span className="grid h-[22px] w-[22px] flex-none place-items-center rounded-full bg-ava-600 text-white">
          <AdminIcon name="check" className="h-3.5 w-3.5" />
          <span className="sr-only">Selecionado</span>
        </span>
      </div>
      <Button
        id={otherId}
        variant="ghost"
        size="sm"
        icon="plus"
        className="mt-2 -ml-2 self-start"
        onClick={() => {
          onUseOther()
          focusLater(numberFieldId)
        }}
        disabled={disabled}
        aria-expanded={false}
        aria-controls={controlsId}
      >
        Usar outro cartão
      </Button>
    </div>
  )
}

export default SavedCardOption
