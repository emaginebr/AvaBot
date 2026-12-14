import type { ChatLimitKey, ChatProtectionInfo, ChatProtectionUpdateInfo } from '../../../types/aiConfig'

const FIELD_BY_KEY: Record<ChatLimitKey, keyof Omit<ChatProtectionUpdateInfo, 'dailyCapPercent'>> = {
  questions_per_minute: 'questionsPerMinute',
  questions_per_session: 'questionsPerSession',
  sessions_per_hour_per_origin: 'sessionsPerHourPerOrigin',
  connections_per_origin: 'connectionsPerOrigin',
  messages_per_minute_per_contact: 'messagesPerMinutePerContact',
}

/**
 * Feature 041: a API recebe o estado completo; monta a partir do estado atual (o que está no padrão vai `null`)
 * e aplica só a mudança pedida.
 */
export const buildSecurityUpdate = (
  info: ChatProtectionInfo,
  change: { dailyCapPercent: number | null } | { key: ChatLimitKey; value: number | null },
): ChatProtectionUpdateInfo => {
  const update: ChatProtectionUpdateInfo = {
    dailyCapPercent: info.isDefaultCap ? null : info.dailyCapPercent,
    questionsPerMinute: null,
    questionsPerSession: null,
    sessionsPerHourPerOrigin: null,
    connectionsPerOrigin: null,
    messagesPerMinutePerContact: null,
  }
  for (const limit of info.limits) update[FIELD_BY_KEY[limit.key]] = limit.isDefault ? null : limit.value
  if ('key' in change) update[FIELD_BY_KEY[change.key]] = change.value
  else update.dailyCapPercent = change.dailyCapPercent
  return update
}
