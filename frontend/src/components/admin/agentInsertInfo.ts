import type { AgentInfo, AgentInsertInfo } from '../../types/agent'

/**
 * Corpo do `PUT agents/{id}` com os dados atuais do agente. Campos ausentes (aparência, feature 039)
 * mantêm o valor salvo; o token do Telegram nunca vem da API e vai vazio (mantém o salvo); o plano
 * não muda por aqui (página Plano), então vai o atual.
 */
export const agentToInsertInfo = (agent: AgentInfo): AgentInsertInfo => ({
  name: agent.name,
  description: agent.description,
  collectName: agent.collectName,
  collectEmail: agent.collectEmail,
  collectPhone: agent.collectPhone,
  telegramBotName: agent.telegramBotName,
  telegramBotToken: null,
  planKey: agent.planKey ?? null,
  billingCycle: agent.billingCycle ?? null,
})
