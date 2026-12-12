import type { AgentTestPowerBIQueryInfo } from './powerbi'
import type { BillingCycle, PlanFeatures, RequiresPaymentInfo } from './plan'

export interface AgentInfo {
  agentId: number;
  name: string;
  slug: string;
  description: string | null;
  status: number;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
  /** Feature 027: modo e modelo efetivos (no modo AvaBot, os do sistema). */
  aiMode: 'avabot' | 'own';
  aiProvider: 'openai' | 'qwen' | 'claude' | null;
  aiModel: string | null;
  telegramBotName: string | null;
  /** Credenciais nunca vêm da API: só se estão configuradas. */
  hasTelegramBotToken: boolean;
  hasTelegramWebhookSecret: boolean;
  hasWhatsappToken: boolean;
  powerBIEnabled: boolean;
  /** Quem pediu é o dono (só ele suspende/reativa e remove membros). */
  isOwner: boolean;
  ownerName: string | null;
  /** Feature 028: plano do agente. */
  planKey: string;
  planName: string;
  billingCycle: BillingCycle;
  /** Nome que o visitante vê: "Ava" quando o plano não permite personalizar. */
  displayName: string;
  /** Relativo à API (ex.: /agents/{slug}/image?v=...); nulo = imagem padrão. */
  imageUrl: string | null;
  /** Feature 030: chave da imagem pronta escolhida ("ava", "bia"); nula = imagem própria ou padrão. */
  imagePreset: string | null;
  features: PlanFeatures;
  createdAt: string;
  updatedAt: string;
  /**
   * Feature 032, só na resposta da criação: o plano pago pedido ainda precisa ser assinado (o agente
   * nasce no Gratuito). Ausente quando não há pagamento a fazer.
   */
  requiresPayment?: RequiresPaymentInfo | null;
  /** Feature 039: aparência do widget (`null` na cor e na mensagem = padrões). */
  widgetColor?: string | null;
  /** 1 = Grande, 2 = Pequeno, 3 = Redondo. */
  widgetAvatarStyle?: AgentWidgetAvatarStyle;
  widgetAllowClose?: boolean;
  widgetGreeting?: string | null;
}

/** Feature 039: estilo do avatar do widget (1 = Grande, 2 = Pequeno, 3 = Redondo). */
export type AgentWidgetAvatarStyle = 1 | 2 | 3;

/** Feature 039: estilo do avatar como vem do `chat-config`. */
export type WidgetAvatarVariant = 'large' | 'small' | 'round';

/** Feature 030: imagem pronta do catálogo da AvaBot (`imageUrl` relativo à API, com `?v=`). */
export interface AgentImagePreset {
  key: string;
  name: string;
  imageUrl: string;
}

/** Resultado do envio de arquivo e da escolha de imagem pronta (`imagePreset` nulo no envio). */
export interface AgentImageUploadInfo {
  imageUrl: string | null;
  imagePreset: string | null;
}

export interface AgentInsertInfo {
  name: string;
  description: string | null;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
  telegramBotName: string | null;
  /** Na edição, vazio mantém o token salvo. */
  telegramBotToken: string | null;
  /** Apaga o token salvo (só na edição). */
  removeTelegramBotToken?: boolean;
  /** Feature 028: obrigatórios na criação; na edição vão os valores atuais (a troca fica na página Plano). */
  planKey: string | null;
  billingCycle: BillingCycle | null;
  /** Feature 039: ausentes mantêm o valor atual; cor e mensagem vazias voltam ao padrão. */
  widgetColor?: string | null;
  widgetAvatarStyle?: AgentWidgetAvatarStyle;
  widgetAllowClose?: boolean;
  widgetGreeting?: string | null;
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
  /** Feature 028: nome e imagem efetivos (o chat usa estes, não `name`). */
  displayName?: string;
  imageUrl?: string | null;
  description: string | null;
  collectName: boolean;
  collectEmail: boolean;
  collectPhone: boolean;
  /** Feature 039: aparência efetiva, já com os padrões aplicados pela API. */
  color: string;
  avatarStyle: WidgetAvatarVariant;
  allowClose: boolean;
  greeting: string;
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
