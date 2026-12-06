import { create } from 'zustand'
import { AgentMemberService } from '../Services/AgentMemberService'
import type { AgentInviteInfo, AgentMemberInfo } from '../types/agentMember'
import type { Result } from '../types/result'

interface AgentMemberStoreState {
  agentId: number | null
  members: AgentMemberInfo[]
  invites: AgentInviteInfo[]
  loading: boolean
  error: string | null
  load: (agentId: number) => Promise<void>
  createInvite: (agentId: number, email: string) => Promise<Result<AgentInviteInfo>>
  cancelInvite: (agentId: number, inviteId: number) => Promise<Result<null>>
  removeMember: (agentId: number, userId: number) => Promise<Result<null>>
  leave: (agentId: number) => Promise<Result<null>>
}

/** Membros e convites do agente selecionado (feature 023). */
export const useAgentMemberStore = create<AgentMemberStoreState>((set) => ({
  agentId: null,
  members: [],
  invites: [],
  loading: false,
  error: null,

  load: async (agentId) => {
    set((state) => ({
      loading: true,
      error: null,
      agentId,
      ...(state.agentId !== agentId ? { members: [], invites: [] } : {}),
    }))
    try {
      const [members, invites] = await Promise.all([
        AgentMemberService.listMembers(agentId),
        AgentMemberService.listInvites(agentId),
      ])
      if (!members.sucesso) {
        set({ error: members.mensagem || 'Não foi possível carregar os membros', loading: false })
        return
      }
      set({
        members: members.dados ?? [],
        invites: invites.sucesso ? invites.dados ?? [] : [],
        error: invites.sucesso ? null : invites.mensagem || 'Não foi possível carregar os convites',
        loading: false,
      })
    } catch {
      set({ error: 'Erro ao conectar com o servidor', loading: false })
    }
  },

  createInvite: async (agentId, email) => {
    const result = await AgentMemberService.createInvite(agentId, email)
    if (result.sucesso && result.dados) {
      const invite = result.dados
      set((state) => ({
        invites: [invite, ...state.invites.filter((i) => i.agentInviteId !== invite.agentInviteId)],
      }))
    }
    return result
  },

  cancelInvite: async (agentId, inviteId) => {
    const result = await AgentMemberService.cancelInvite(agentId, inviteId)
    if (result.sucesso) set((state) => ({ invites: state.invites.filter((i) => i.agentInviteId !== inviteId) }))
    return result
  },

  removeMember: async (agentId, userId) => {
    const result = await AgentMemberService.removeMember(agentId, userId)
    if (result.sucesso) set((state) => ({ members: state.members.filter((m) => m.userId !== userId) }))
    return result
  },

  leave: async (agentId) => {
    const result = await AgentMemberService.leave(agentId)
    if (result.sucesso) set({ agentId: null, members: [], invites: [] })
    return result
  },
}))
