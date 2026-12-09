import type { ReactNode } from 'react'
import { useNavigate } from 'react-router-dom'
import AdminIcon from '../AdminIcon'
import { useAuthStore } from '../../../stores/useAuthStore'
import { WizardStepper, WizardStepperMobile } from './WizardStepper'
import type { WizardStepperProps } from './WizardStepper'

interface FocusLayoutProps extends WizardStepperProps {
  children: ReactNode
}

const LogoMark = () => (
  <svg viewBox="0 0 24 24" fill="currentColor" className="h-[18px] w-[18px]" aria-hidden="true">
    <path d="M4.913 2.658c2.075-.27 4.19-.408 6.337-.408 2.147 0 4.262.139 6.337.408 1.922.25 3.291 1.861 3.405 3.727a4.403 4.403 0 00-1.032-.211 50.89 50.89 0 00-8.42 0c-2.358.196-4.04 2.19-4.04 4.434v4.286a4.47 4.47 0 002.433 3.984L7.28 21.53A.75.75 0 016 21v-4.03a48.527 48.527 0 01-1.087-.128C2.905 16.58 1.5 14.833 1.5 12.862V6.638c0-1.97 1.405-3.718 3.413-3.979z" />
    <path d="M15.75 7.5c-1.376 0-2.739.057-4.086.169C10.124 7.797 9 9.103 9 10.609v4.285c0 1.507 1.128 2.814 2.67 2.94 1.243.102 2.5.157 3.768.165l2.782 2.781a.75.75 0 001.28-.53v-2.39l.33-.026c1.542-.125 2.67-1.433 2.67-2.94v-4.286c0-1.505-1.125-2.811-2.664-2.94A49.392 49.392 0 0015.75 7.5z" />
  </svg>
)

/**
 * Layout em foco do wizard "Crie seu agente" (feature 036): sem o menu lateral, com o logo (não é
 * link), as etapas e "Sair". Usado por `/admin/comecar` e pelo checkout com `origem=primeiro-agente`.
 * "Sair" faz logout: sem agente, o painel inteiro volta ao wizard, então "Fechar" não teria saída.
 */
const FocusLayout = ({ children, ...stepper }: FocusLayoutProps) => {
  const logout = useAuthStore((state) => state.logout)
  const navigate = useNavigate()

  const handleLogout = () => {
    logout()
    navigate('/login', { replace: true })
  }

  return (
    <div className="flex min-h-dvh flex-col bg-white font-ui text-ink">
      <header className="sticky top-0 z-30 border-b border-gray-100 bg-white/90 backdrop-blur-lg">
        <div className="mx-auto flex h-16 max-w-6xl items-center gap-4 px-4 sm:px-6">
          <span className="inline-flex flex-none items-center gap-2.5" aria-label="AvaBot">
            <span
              aria-hidden="true"
              className="flex h-8 w-8 items-center justify-center rounded-[10px] bg-ava-600 text-white shadow-[0_4px_12px_-2px_rgb(31_69_241/0.55)]"
            >
              <LogoMark />
            </span>
            <span aria-hidden="true" className="font-brand text-lg leading-[26px] font-semibold text-ink max-[359px]:sr-only">
              AvaBot
            </span>
          </span>
          <WizardStepper {...stepper} />
          <button
            type="button"
            onClick={handleLogout}
            className="ml-auto inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-lg px-3 text-[13.5px] font-medium text-ink-2 hover:bg-gray-50 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 md:ml-0"
          >
            <AdminIcon name="logout" className="h-4 w-4" />
            Sair
          </button>
        </div>
        <WizardStepperMobile {...stepper} />
      </header>
      <div className="flex flex-1 flex-col">{children}</div>
    </div>
  )
}

export default FocusLayout
