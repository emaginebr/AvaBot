import AgentAppearanceSection from '../../components/admin/AgentAppearanceSection'
import PageHeader from '../../components/admin/ui/PageHeader'
import { NoAgentState } from '../../components/admin/ui/States'
import { useAgentStore } from '../../stores/useAgentStore'

const TITLE = 'Aparência'
const DESCRIPTION = 'Imagem, cor, avatar e mensagem do chat, e o código para instalar o agente no seu site.'

/**
 * Aparência do agente ativo (feature 039): vale para o widget instalado no site e para o chat do
 * painel. Salvar recarrega o store, que atualiza o agente selecionado.
 */
const AgentAppearancePage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent?.name} title={TITLE} description={DESCRIPTION} />
      {selectedAgent ? (
        <div className="w-full max-w-[960px]">
          <AgentAppearanceSection key={selectedAgent.agentId} agent={selectedAgent} />
        </div>
      ) : (
        <NoAgentState purpose="editar a aparência" />
      )}
    </div>
  )
}

export default AgentAppearancePage
