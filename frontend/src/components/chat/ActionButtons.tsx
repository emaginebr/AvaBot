import type { CSSProperties } from 'react'
import { onPrimaryOr, primaryOr } from '../../utils/widgetColor'

interface ActionButtonsProps {
  onSelect: (optionText: string) => void
  /** Cor explícita (chat do painel); sem ela, a do agente (`--ava-primary`, feature 039). */
  color?: string
}

const OPTIONS = ['Desejo retomar nossa última conversa', 'Iniciar uma nova conversa']

const ActionButtons = ({ onSelect, color }: ActionButtonsProps) => {
  const style = {
    '--ab-color': primaryOr(color),
    '--ab-on-color': onPrimaryOr(color),
  } as CSSProperties

  return (
    <div className="flex flex-col gap-2 px-4 py-3" style={style}>
      {OPTIONS.map((option) => (
        <button
          key={option}
          type="button"
          onClick={() => onSelect(option)}
          className="w-full rounded-lg border-2 border-[color:var(--ab-color)] px-4 py-2.5 text-sm font-medium text-[color:var(--ab-color)] transition-colors hover:bg-[var(--ab-color)] hover:text-[color:var(--ab-on-color)] focus-visible:bg-[var(--ab-color)] focus-visible:text-[color:var(--ab-on-color)] focus-visible:outline-none"
        >
          {option}
        </button>
      ))}
    </div>
  )
}

export default ActionButtons
