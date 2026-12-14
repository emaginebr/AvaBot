import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import ChatBlocksCard from '../../components/admin/security/ChatBlocksCard'
import ChatLimitsCard from '../../components/admin/security/ChatLimitsCard'
import DailyCapCard from '../../components/admin/security/DailyCapCard'
import { buildSecurityUpdate } from '../../components/admin/security/securityUpdate'
import PageHeader from '../../components/admin/ui/PageHeader'
import { ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import { AiConfigService } from '../../Services/AiConfigService'
import { useAgentStore } from '../../stores/useAgentStore'
import type { ChatBlocksSummaryInfo, ChatLimitKey, ChatProtectionInfo } from '../../types/aiConfig'

const TITLE = 'Segurança'
const DESCRIPTION = 'Limites do atendimento, teto diário de tokens e perguntas bloqueadas.'
const FAILURE_MESSAGE = 'Não foi possível carregar a segurança do agente'

/** Conteúdo da página para um agente; remontado a cada troca de agente. */
const SecurityContent = ({ agentId }: { agentId: number }) => {
  const [info, setInfo] = useState<ChatProtectionInfo | null>(null)
  const [blocks, setBlocks] = useState<ChatBlocksSummaryInfo | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let alive = true
    Promise.all([AiConfigService.getChatProtection(agentId), AiConfigService.getChatBlocks(agentId, 30)])
      .then(([protection, blockSummary]) => {
        if (!alive) return
        if (!protection.sucesso || !protection.dados) {
          setError(protection.mensagem || FAILURE_MESSAGE)
          return
        }
        setError(null)
        setInfo(protection.dados)
        setBlocks(blockSummary.sucesso ? blockSummary.dados : null)
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[AgentSecurityPage] falha ao carregar:', err)
        setError(FAILURE_MESSAGE)
      })
    return () => {
      alive = false
    }
  }, [agentId, reload])

  const save = async (change: Parameters<typeof buildSecurityUpdate>[1], success: string) => {
    if (!info) return
    setSaving(true)
    try {
      const result = await AiConfigService.updateChatProtection(agentId, buildSecurityUpdate(info, change))
      if (result.sucesso && result.dados) {
        setInfo(result.dados)
        toast.success(success)
      } else {
        toast.error(result.mensagem || 'Não foi possível salvar')
      }
    } catch (err) {
      console.error('[AgentSecurityPage] falha ao salvar:', err)
      toast.error('Não foi possível salvar')
    } finally {
      setSaving(false)
    }
  }

  if (error) return <ErrorState description={error} onRetry={() => setReload((n) => n + 1)} />
  if (!info) return <LoadingState rows={3} />

  return (
    <div className="flex w-full max-w-[960px] flex-col gap-5">
      <ChatLimitsCard
        info={info}
        saving={saving}
        onSave={(key: ChatLimitKey, value) =>
          void save({ key, value }, value == null ? 'Limite voltou ao padrão' : 'Limite salvo')
        }
      />
      <DailyCapCard
        key={`${info.dailyCapPercent}:${info.isDefaultCap}`}
        info={info}
        saving={saving}
        onSave={(value) => void save({ dailyCapPercent: value }, value == null ? 'Teto diário voltou ao padrão' : 'Teto diário salvo')}
      />
      {blocks && <ChatBlocksCard blocks={blocks} />}
    </div>
  )
}

/**
 * "Segurança" (feature 041): limites do atendimento, teto diário de tokens e perguntas bloqueadas do agente ativo.
 * Membros veem; só o dono altera.
 */
const AgentSecurityPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent?.name} title={TITLE} description={DESCRIPTION} />
      {selectedAgent ? (
        <SecurityContent key={selectedAgent.agentId} agentId={selectedAgent.agentId} />
      ) : (
        <NoAgentState purpose="ver a segurança do agente" />
      )}
    </div>
  )
}

export default AgentSecurityPage
