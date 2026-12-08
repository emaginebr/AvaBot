import type { AgentImagePreset, AgentImageUploadInfo } from '../types/agent'
import type { Result } from '../types/result'
import { getAgentApiUrl, isApiUrlOverridden } from './AgentService'
import { AuthService } from './AuthService'

export type { AgentImageUploadInfo } from '../types/agent'

/** Imagem padrão da Ava (public/images), usada quando o agente não tem imagem ou o plano não permite. */
export const DEFAULT_AGENT_IMAGE = '/images/ava-default.svg'

const handleResponse = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[AgentImageService] ${action} — 401 Unauthorized, redirecionando para login`)
    return { sucesso: false, mensagem: 'Sessão expirada', erros: [], dados: null as T }
  }

  if (!response.ok) {
    let errorBody: Result<T> | null = null
    try {
      errorBody = await response.json()
    } catch {
      // response não é JSON (ex.: 413 do proxy)
    }
    const mensagem =
      errorBody?.mensagem ||
      (response.status === 413 ? 'A imagem deve ter até 2 MB.' : `Erro ${response.status}: ${response.statusText}`)
    console.error(`[AgentImageService] ${action} — HTTP ${response.status}:`, mensagem, errorBody?.erros)
    return { sucesso: false, mensagem, erros: errorBody?.erros || [], dados: null as T }
  }

  return response.json()
}

/** Origem da AvaBot quando o widget roda em outro site (a imagem padrão fica no frontend da AvaBot). */
const widgetOrigin = (): string => {
  if (!isApiUrlOverridden()) return ''
  try {
    return new URL(getAgentApiUrl()).origin
  } catch {
    return ''
  }
}

/** Feature 028: imagem do agente (só o dono, plano com personalização); feature 030: imagens prontas. */
export const AgentImageService = {
  /**
   * URL para o `<img>`: `imageUrl` vem relativo à API (`/agents/{slug}/image?v=...`) e ganha a base
   * da API; sem imagem, a padrão da Ava.
   */
  resolveUrl: (imageUrl: string | null | undefined): string => {
    if (imageUrl) return /^(https?:|data:|blob:)/i.test(imageUrl) ? imageUrl : `${getAgentApiUrl()}${imageUrl}`
    return `${widgetOrigin()}${DEFAULT_AGENT_IMAGE}`
  },

  /** PUT multipart, campo `file`. Recusas: "Envie uma imagem PNG, JPG ou WebP." / "A imagem deve ter até 2 MB.". */
  upload: async (agentId: number, file: File): Promise<Result<AgentImageUploadInfo>> => {
    console.log(`[AgentImageService] upload — PUT /agents/${agentId}/image (${file.size} bytes)`)
    const formData = new FormData()
    formData.append('file', file)
    const response = await fetch(`${getAgentApiUrl()}/agents/${agentId}/image`, {
      method: 'PUT',
      headers: AuthService.getAuthHeadersWithoutContentType(),
      body: formData,
    })
    return handleResponse(response, 'upload')
  },

  /** Volta à imagem padrão (200 mesmo sem imagem). */
  remove: async (agentId: number): Promise<Result<object | null>> => {
    console.log(`[AgentImageService] remove — DELETE /agents/${agentId}/image`)
    const response = await fetch(`${getAgentApiUrl()}/agents/${agentId}/image`, {
      method: 'DELETE',
      headers: AuthService.getAuthHeaders(),
    })
    return handleResponse(response, 'remove')
  },

  /** Feature 030: imagens prontas ativas, na ordem da galeria (qualquer membro logado). */
  listPresets: async (): Promise<Result<AgentImagePreset[]>> => {
    console.log('[AgentImageService] listPresets — GET /agent-image-presets')
    const response = await fetch(`${getAgentApiUrl()}/agent-image-presets`, {
      headers: AuthService.getAuthHeaders(),
    })
    return handleResponse(response, 'listPresets')
  },

  /**
   * Feature 030: escolhe uma imagem pronta (só o dono). Descarta a imagem própria; a mesma chave de
   * antes devolve 200 sem mudança. Recusa: "Imagem não encontrada." (400).
   */
  selectPreset: async (agentId: number, preset: string): Promise<Result<AgentImageUploadInfo>> => {
    console.log(`[AgentImageService] selectPreset — PUT /agents/${agentId}/image/preset (${preset})`)
    const response = await fetch(`${getAgentApiUrl()}/agents/${agentId}/image/preset`, {
      method: 'PUT',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify({ preset }),
    })
    return handleResponse(response, 'selectPreset')
  },
}
