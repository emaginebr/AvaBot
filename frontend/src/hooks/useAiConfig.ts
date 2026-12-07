import { useCallback, useEffect, useState } from 'react'
import { AiConfigService } from '../Services/AiConfigService'
import type {
  AgentAiConfigInfo,
  AgentAiConfigUpdateInfo,
  AiCatalogInfo,
  AiConnectionTestResult,
} from '../types/aiConfig'

interface LoadedState {
  key: string
  catalog: AiCatalogInfo | null
  config: AgentAiConfigInfo | null
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar os modelos de IA'

/**
 * Catálogo + configuração de IA do agente (feature 027). Salvar e testar devolvem o Result para a
 * página mostrar os erros junto dos campos.
 */
export const useAiConfig = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const [saving, setSaving] = useState(false)
  const [testing, setTesting] = useState(false)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    Promise.all([AiConfigService.getCatalog(), AiConfigService.getConfig(agentId)])
      .then(([catalog, config]) => {
        if (!alive) return
        if (catalog.sucesso && config.sucesso && catalog.dados && config.dados) {
          setState({ key, catalog: catalog.dados, config: config.dados, error: null })
        } else {
          setState({
            key,
            catalog: null,
            config: null,
            error: (!config.sucesso ? config.mensagem : catalog.mensagem) || FAILURE_MESSAGE,
          })
        }
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[useAiConfig] falha ao carregar:', err)
        setState({ key, catalog: null, config: null, error: FAILURE_MESSAGE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const save = useCallback(
    async (info: AgentAiConfigUpdateInfo) => {
      if (agentId == null) return null
      setSaving(true)
      try {
        const result = await AiConfigService.updateConfig(agentId, info)
        if (result.sucesso && result.dados) {
          setState((prev) => (prev ? { ...prev, config: result.dados } : prev))
        }
        return result
      } finally {
        setSaving(false)
      }
    },
    [agentId],
  )

  const test = useCallback(
    async (info: AgentAiConfigUpdateInfo): Promise<AiConnectionTestResult> => {
      if (agentId == null) return { success: false, message: 'Selecione um agente.' }
      setTesting(true)
      try {
        const result = await AiConfigService.testConnection(agentId, info)
        return result.sucesso && result.dados
          ? result.dados
          : { success: false, message: result.mensagem || 'Não foi possível testar a conexão.' }
      } catch {
        return { success: false, message: 'Não foi possível testar a conexão.' }
      } finally {
        setTesting(false)
      }
    },
    [agentId],
  )

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])
  const current = agentId != null && state?.key === key ? state : null

  return {
    catalog: current?.catalog ?? null,
    config: current?.config ?? null,
    loading: agentId != null && !current,
    error: current?.error ?? null,
    saving,
    testing,
    save,
    test,
    reload,
  }
}
