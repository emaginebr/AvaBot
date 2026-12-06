import type { AgentTestPowerBIQueryInfo } from './powerbi'

export interface AgentInfo {
  agentId: number;
  name: string;
  slug: string;
  description: string | null;
  systemPrompt: string;
  status: number;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
  chatModel: string;
  hasOpenAIApiKey: boolean;
  telegramBotName: string | null;
  telegramBotToken: string | null;
  telegramWebhookSecret: string | null;
  powerBIEnabled: boolean;
  /** Quem pediu é o dono (só ele suspende/reativa e remove membros). */
  isOwner: boolean;
  ownerName: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AgentInsertInfo {
  name: string;
  description: string | null;
  systemPrompt: string;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
  chatModel: string;
  telegramBotName: string | null;
  telegramBotToken: string | null;
  /** Nova chave em texto claro; sai apenas na requisicao. Nulo/vazio preserva a salva. */
  openAIApiKey: string | null;
  /** Remocao explicita da credencial salva. */
  removeOpenAIApiKey: boolean;
}

export interface AgentOpenAIDiagnoseResult {
  success: boolean;
  message: string;
}

export interface TelegramWebhookInfo {
  agentId: number;
  agentSlug: string;
  webhookUrl: string | null;
  isConfigured: boolean;
}

export interface WhatsappQrCodeInfo {
  agentSlug: string;
  qrCode: string;
}

export interface WhatsappStatusInfo {
  agentSlug: string;
  status: string;
  isConnected: boolean;
  // QR Code atual (data URL) enquanto a sessao aguarda o pareamento.
  qrCode?: string | null;
}

export interface AgentChatConfigInfo {
  name: string;
  description: string | null;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
}

export interface AgentTestMessage {
  role: 'assistant' | 'user';
  content: string;
}

export interface AgentTestResult {
  searchQuery: string;
  searchResults: string[];
  systemPrompt: string;
  messages: AgentTestMessage[];
  assistantResponse: string;
  powerBIQueries: AgentTestPowerBIQueryInfo[];
  historyOmittedCount?: number;
}
