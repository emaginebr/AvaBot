interface SignupStepIndicatorProps {
  /** Etapa atual do cadastro. */
  step: 1 | 2
  /** "Sua conta", "Confirme seu e-mail" ou "concluída". */
  label: string
  /** Etapa 2 concluída (tudo verde). */
  done?: boolean
}

/**
 * Indicador do cadastro em 2 etapas (feature 036): "Etapa {n} de 2: {rótulo}" e uma barra de 2
 * segmentos. A barra é decorativa; o texto diz a etapa.
 */
const SignupStepIndicator = ({ step, label, done = false }: SignupStepIndicatorProps) => {
  const segment = (index: 1 | 2) => {
    if (done || index < step) return 'bg-ok'
    if (index === step) return 'bg-ava-600'
    return 'bg-gray-200'
  }
  return (
    <div className="mb-4 text-left">
      <p className={`m-0 text-[12.5px] font-medium ${done ? 'text-ok' : 'text-ava-700'}`}>
        Etapa {step} de 2: <span className="text-ink">{label}</span>
      </p>
      <div aria-hidden="true" className="mt-2 grid grid-cols-2 gap-1.5">
        <span className={`h-1.5 rounded-full ${segment(1)}`} />
        <span className={`h-1.5 rounded-full ${segment(2)}`} />
      </div>
    </div>
  )
}

export default SignupStepIndicator
