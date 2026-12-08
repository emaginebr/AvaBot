import { useRef } from 'react'
import type { KeyboardEvent } from 'react'
import { AgentImageService } from '../../Services/AgentImageService'
import type { AgentImagePreset } from '../../types/agent'
import { cx } from './ui/cx'
import Spinner from './ui/Spinner'

interface AgentImagePresetPickerProps {
  presets: AgentImagePreset[]
  /** Chave em uso (ou a recém-clicada, enquanto salva); nula = nenhuma imagem pronta. */
  selected: string | null
  /** Só para ver (membro não dono) ou travado pelo plano: sem clique. */
  disabled?: boolean
  /** Miniatura salvando agora (mostra o indicador e trava o grupo). */
  busyKey?: string | null
  /** Id do título visível do grupo. */
  labelledBy?: string
  /** Id da mensagem de erro abaixo do grupo. */
  describedBy?: string
  /** Esmaece as miniaturas (plano sem personalização). */
  dimmed?: boolean
  onSelect: (key: string) => void
}

/**
 * Galeria de imagens prontas (feature 030, contracts/ui.md): miniaturas redondas de 56 px com o nome
 * embaixo, em `role="radiogroup"`. As setas movem o foco (sem salvar); Enter ou Espaço escolhe, porque
 * a escolha salva na hora e pode pedir confirmação.
 */
const AgentImagePresetPicker = ({
  presets,
  selected,
  disabled = false,
  busyKey = null,
  labelledBy,
  describedBy,
  dimmed = false,
  onSelect,
}: AgentImagePresetPickerProps) => {
  const itemsRef = useRef<(HTMLButtonElement | null)[]>([])
  const busy = busyKey != null
  const inactive = disabled || busy
  const selectedIndex = presets.findIndex((preset) => preset.key === selected)
  // Foco itinerante: só a opção marcada (ou a primeira) entra na ordem do Tab.
  const tabbableIndex = selectedIndex >= 0 ? selectedIndex : 0

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const last = presets.length - 1
    let next: number | null = null
    switch (event.key) {
      case 'ArrowRight':
      case 'ArrowDown':
        next = index >= last ? 0 : index + 1
        break
      case 'ArrowLeft':
      case 'ArrowUp':
        next = index <= 0 ? last : index - 1
        break
      case 'Home':
        next = 0
        break
      case 'End':
        next = last
        break
      default:
        return
    }
    event.preventDefault()
    itemsRef.current[next]?.focus()
  }

  return (
    <div
      role="radiogroup"
      aria-labelledby={labelledBy}
      aria-describedby={describedBy}
      aria-disabled={disabled || undefined}
      aria-busy={busy || undefined}
      className={cx('flex flex-wrap gap-3', dimmed && 'opacity-50 grayscale')}
    >
      {presets.map((preset, index) => {
        const checked = preset.key === selected
        const saving = preset.key === busyKey
        return (
          <button
            key={preset.key}
            ref={(el) => {
              itemsRef.current[index] = el
            }}
            type="button"
            role="radio"
            aria-checked={checked}
            aria-disabled={inactive || undefined}
            tabIndex={index === tabbableIndex ? 0 : -1}
            onClick={() => {
              if (!inactive && !checked) onSelect(preset.key)
            }}
            onKeyDown={(event) => handleKeyDown(event, index)}
            className={cx(
              'group flex w-[72px] flex-col items-center gap-1.5 rounded-xl border-0 bg-transparent p-1 text-center',
              'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600',
              inactive ? 'cursor-default' : 'cursor-pointer',
            )}
          >
            <span className="relative block h-14 w-14">
              <img
                src={AgentImageService.resolveUrl(preset.imageUrl)}
                alt=""
                width={56}
                height={56}
                loading="lazy"
                className={cx(
                  'h-14 w-14 rounded-full bg-ava-50 object-cover transition-shadow motion-reduce:transition-none',
                  checked
                    ? 'ring-2 ring-ava-600 ring-offset-2'
                    : cx('ring-1 ring-gray-200', !inactive && 'group-hover:ring-2 group-hover:ring-ava-200'),
                )}
              />
              {saving && (
                <span className="absolute inset-0 grid place-items-center rounded-full bg-white/70 text-ava-700">
                  <Spinner className="h-5 w-5" />
                </span>
              )}
            </span>
            <span className={cx('text-[12.5px] leading-tight', checked ? 'font-semibold text-ink' : 'text-ink-2')}>
              {preset.name}
            </span>
          </button>
        )
      })}
    </div>
  )
}

export default AgentImagePresetPicker
