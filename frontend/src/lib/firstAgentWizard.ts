import { AgentImageService } from '../Services/AgentImageService'

/**
 * Feature 036: marcador do wizard "Crie seu agente" no `sessionStorage`. Guarda o id do agente criado
 * na etapa 1, para que `/admin/comecar` reconheça o próprio fluxo depois que a conta passa a ter um
 * agente (etapa 2, recarregar a página, voltar do pagamento). Uma conta com agentes que abre
 * `/admin/comecar` sem este marcador volta para `/admin`. É limpo ao concluir o wizard.
 */
export const FIRST_AGENT_WIZARD_STORAGE_KEY = 'avabot.firstAgentWizard'

export interface FirstAgentWizardState {
  agentId: number
  /**
   * Imagem pronta escolhida na etapa 1 que ainda não foi gravada: o Gratuito não inclui "Nome e
   * imagem", então a API só aceita a imagem depois que o plano pago é confirmado.
   */
  pendingPreset: string | null
}

export const readFirstAgentWizard = (): FirstAgentWizardState | null => {
  try {
    const raw = sessionStorage.getItem(FIRST_AGENT_WIZARD_STORAGE_KEY)
    if (!raw) return null
    const parsed = JSON.parse(raw) as Partial<FirstAgentWizardState>
    if (typeof parsed.agentId !== 'number' || !Number.isSafeInteger(parsed.agentId) || parsed.agentId <= 0) return null
    return { agentId: parsed.agentId, pendingPreset: typeof parsed.pendingPreset === 'string' ? parsed.pendingPreset : null }
  } catch {
    return null
  }
}

export const saveFirstAgentWizard = (state: FirstAgentWizardState): void => {
  try {
    sessionStorage.setItem(FIRST_AGENT_WIZARD_STORAGE_KEY, JSON.stringify(state))
  } catch {
    // Armazenamento indisponível: o wizard segue, mas não sobrevive a um recarregamento.
  }
}

/**
 * Grava a imagem pronta que ficou pendente (chamado quando o plano pago é confirmado no checkout
 * do wizard). Sem pendência ou com falha, não faz nada: a imagem pode ser escolhida no painel.
 */
export const applyPendingPreset = async (): Promise<void> => {
  const state = readFirstAgentWizard()
  if (!state?.pendingPreset) return
  try {
    const result = await AgentImageService.selectPreset(state.agentId, state.pendingPreset)
    if (result.sucesso) saveFirstAgentWizard({ ...state, pendingPreset: null })
  } catch {
    // Sem conexão: a imagem fica para o painel.
  }
}

export const clearFirstAgentWizard = (): void => {
  try {
    sessionStorage.removeItem(FIRST_AGENT_WIZARD_STORAGE_KEY)
  } catch {
    // Nada a fazer.
  }
}
