import { useEffect, useState } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { toast } from 'sonner'
import AgentAppearanceSection from '../../components/admin/AgentAppearanceSection'
import AgentForm from '../../components/admin/AgentForm'
import { agentToInsertInfo } from '../../components/admin/agentInsertInfo'
import { checkoutUrl } from '../../components/admin/payments/checkout/checkoutParams'
import PageHeader from '../../components/admin/ui/PageHeader'
import { AgentService } from '../../Services/AgentService'
import { useAgentStore } from '../../stores/useAgentStore'
import type { AgentInfo, AgentInsertInfo } from '../../types/agent'
import { FREE_PLAN_KEY } from '../../types/plan'

const AgentFormPage = () => {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const [initialData, setInitialData] = useState<AgentInsertInfo | undefined>()
  const [agent, setAgent] = useState<AgentInfo | null>(null)
  const [loading, setLoading] = useState(false)
  // Muda a cada carga do agente; remonta o formulário para ele partir dos dados recebidos.
  const [formVersion, setFormVersion] = useState(0)
  const isEditing = Boolean(id)
  // A imagem trocada no formulário atualiza a lista do store; o agente da página acompanha.
  const storeAgent = useAgentStore((state) => state.agents.find((a) => a.agentId === Number(id)) ?? null)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const selectAgent = useAgentStore((state) => state.selectAgent)
  const currentAgent = storeAgent ?? agent

  useEffect(() => {
    if (id) {
      AgentService.getAll().then((result) => {
        if (result.sucesso) {
          const found = result.dados.find((a) => a.agentId === Number(id))
          if (found) {
            setAgent(found)
            // Sem os campos de aparência: o "Salvar" do formulário não os altera (feature 039).
            setInitialData(agentToInsertInfo(found))
            setFormVersion((v) => v + 1)
          } else {
            toast.error('Agente não encontrado')
          }
        } else {
          toast.error(result.mensagem || 'Erro ao carregar agente')
        }
      }).catch(() => {
        toast.error('Erro de rede ao carregar agente')
      })
    }
  }, [id])

  const handleSubmit = async (data: AgentInsertInfo) => {
    setLoading(true)
    try {
      const result = isEditing
        ? await AgentService.update(Number(id), data)
        : await AgentService.create(data)

      if (result.sucesso) {
        // Feature 032: um plano pago pedido na criação precisa ser assinado (o agente nasce no Gratuito).
        // `requiresPayment = { requiresPayment: true, planKey, billingCycle }`, só na resposta da criação.
        const info = !isEditing && result.dados ? result.dados.requiresPayment : null
        if (info?.requiresPayment) {
          const planKey = info.planKey || data.planKey
          const billingCycle = info.billingCycle || data.billingCycle || 'monthly'
          if (planKey && planKey !== FREE_PLAN_KEY) {
            // O aviso "Agente criado no plano Gratuito…" aparece no passo 1 do checkout (origem agente-novo).
            await loadAgents()
            const created = useAgentStore.getState().agents.find((a) => a.agentId === result.dados.agentId) ?? result.dados
            selectAgent(created)
            navigate(
              checkoutUrl({
                tipo: 'assinatura',
                agente: created.agentId,
                plano: planKey,
                ciclo: billingCycle,
                origem: 'agente-novo',
              }),
            )
            return
          }
        }
        toast.success(isEditing ? 'Agente atualizado com sucesso' : 'Agente criado com sucesso')
        navigate('/admin/agents')
      } else {
        toast.error(result.mensagem || 'Erro ao salvar agente')
      }
    } catch {
      toast.error('Erro de rede ao salvar agente')
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        backTo={{ to: '/admin/agents', label: 'Meus agentes' }}
        title={isEditing ? 'Editar agente' : 'Novo agente'}
        description={
          isEditing
            ? 'Atualize as informações do agente.'
            : 'Escolha o plano e preencha os dados para criar um novo agente. Ele começa com os modelos da AvaBot e um prompt padrão, que você ajusta em Modelos de IA.'
        }
      />

      <div className="w-full max-w-[960px]">
        <AgentForm
          key={formVersion}
          initialData={initialData}
          agent={currentAgent}
          onSubmit={handleSubmit}
          loading={loading}
          isEditing={isEditing}
        />
        {/* Feature 039: aparência e código de instalação, só com o agente carregado. */}
        {isEditing && currentAgent && (
          <div className="mt-5">
            <AgentAppearanceSection key={currentAgent.agentId} agent={currentAgent} />
          </div>
        )}
      </div>
    </div>
  )
}

export default AgentFormPage
