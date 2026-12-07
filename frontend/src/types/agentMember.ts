/** Membro de um agente (feature 023). Todos têm acesso total; só o dono suspende e remove membros. */
export interface AgentMemberInfo {
  userId: number;
  name: string;
  email: string;
  isOwner: boolean;
  joinedAt: string;
}

/** Convite pendente. O token só vai para membros do agente e permite copiar o link de novo. */
export interface AgentInviteInfo {
  agentInviteId: number;
  email: string;
  invitedByName: string | null;
  expiresAt: string;
  token: string;
  /** Resultado do email do convite (feature 025). Só vem na criação e na renovação. */
  emailStatus?: InviteEmailStatus | null;
}

export type InviteEmailStatus = 'sent' | 'failed' | 'disabled';

/** Resumo público de um convite válido, mostrado a quem abre o link. */
export interface InvitePreviewInfo {
  agentName: string;
  invitedByName: string | null;
  email: string;
  expiresAt: string;
}
