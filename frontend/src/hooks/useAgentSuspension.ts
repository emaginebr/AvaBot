import { useCallback, useState } from 'react'
import { toast } from 'sonner'
import { AgentService } from '../Services/AgentService'
import { useAgentStore } from '../stores/useAgentStore'
import type { AgentInfo } from '../types/agent'
import type { ConfirmOptions } from '../components/admin/ui/ConfirmDialog'

/**
 * Suspender e reativar um agente (feature 023). Só o dono vê essas ações; a suspensão pede
 * confirmação e deixa claro que os dados ficam. Atualiza a lista e o agente selecionado.
 */
export const useAgentSuspension = (confirm: (options: ConfirmOptions) => Promise<boolean>) => {
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [busyId, setBusyId] = useState<number | null>(null)

  const toggle = useCallback(
    async (agent: AgentInfo) => {
      const suspending = agent.status === 1
      const ok = await confirm(
        suspending
          ? {
              title: 'Suspender agente?',
              message: `${agent.name} para de atender no site, no widget, no Telegram e no WhatsApp. Documentos, conversas, configurações e membros continuam guardados, e você pode reativá-lo quando quiser.`,
              confirmLabel: 'Suspender',
              icon: 'power',
            }
          : {
              title: 'Reativar agente?',
              message: `${agent.name} volta a atender em todos os canais, com os mesmos dados de antes.`,
              confirmLabel: 'Reativar',
              tone: 'primary',
              icon: 'power',
            },
      )
      if (!ok) return

      setBusyId(agent.agentId)
      try {
        const result = suspending ? await AgentService.suspend(agent.agentId) : await AgentService.reactivate(agent.agentId)
        if (!result.sucesso) {
          toast.error(result.mensagem || 'Não foi possível alterar a situação do agente')
          return
        }
        toast.success(suspending ? 'Agente suspenso. Os dados foram mantidos' : 'Agente reativado')
        // loadAgents também atualiza o agente selecionado com a situação nova.
        await loadAgents()
      } catch (err) {
        console.error('[useAgentSuspension] erro:', err)
        toast.error('Erro de rede ao alterar a situação do agente')
      } finally {
        setBusyId(null)
      }
    },
    [confirm, loadAgents],
  )

  return { toggle, busyId }
}
