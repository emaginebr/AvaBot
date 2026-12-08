/**
 * Frases mostradas no chat do painel enquanto o agente executa uma função (feature 029,
 * contracts/ui.md). Funções sem frase própria usam a genérica.
 */
const RUNNING_LABELS: Record<string, string> = {
  quem_sou_eu: 'Consultando o agente…',
  obter_agente: 'Consultando o agente…',
  atualizar_agente: 'Atualizando o agente…',
  definir_agente_ativo: 'Alterando a situação do agente…',
  obter_modelos_ia: 'Consultando os modelos de IA…',
  atualizar_modelos_ia: 'Atualizando os modelos de IA…',
  listar_documentos: 'Consultando documentos…',
  adicionar_documento: 'Adicionando documento…',
  reprocessar_documento: 'Reprocessando documento…',
  remover_documento: 'Removendo documento…',
  listar_sessoes: 'Consultando conversas…',
  listar_mensagens: 'Consultando mensagens…',
  listar_consultas_bi: 'Consultando o histórico do Power BI…',
  obter_telegram: 'Consultando o Telegram…',
  registrar_webhook_telegram: 'Registrando o webhook do Telegram…',
  obter_whatsapp: 'Consultando o WhatsApp…',
  obter_acesso_whatsapp: 'Consultando o acesso do WhatsApp…',
  atualizar_acesso_whatsapp: 'Atualizando o acesso do WhatsApp…',
  listar_contatos_whatsapp: 'Consultando contatos do WhatsApp…',
  adicionar_contato_whatsapp: 'Adicionando contato do WhatsApp…',
  atualizar_contato_whatsapp: 'Atualizando contato do WhatsApp…',
  remover_contato_whatsapp: 'Removendo contato do WhatsApp…',
  listar_solicitacoes_whatsapp: 'Consultando solicitações do WhatsApp…',
  aprovar_solicitacao_whatsapp: 'Aprovando solicitação do WhatsApp…',
  rejeitar_solicitacao_whatsapp: 'Rejeitando solicitação do WhatsApp…',
  obter_powerbi: 'Consultando o Power BI…',
  definir_powerbi_ativo: 'Alterando o Power BI…',
  testar_conexao_powerbi: 'Testando a conexão do Power BI…',
  listar_workspaces_powerbi: 'Consultando workspaces do Power BI…',
  listar_datasets_powerbi: 'Consultando datasets do Power BI…',
  vincular_dataset_powerbi: 'Vinculando dataset do Power BI…',
  atualizar_dataset_powerbi: 'Atualizando dataset do Power BI…',
  desvincular_dataset_powerbi: 'Desvinculando dataset do Power BI…',
  gerar_schema_powerbi: 'Gerando o schema do Power BI…',
  obter_schema_powerbi: 'Consultando o schema do Power BI…',
  descrever_schema_powerbi: 'Descrevendo o schema do Power BI…',
  listar_schema: 'Consultando o schema do Power BI…',
  consultar_bi: 'Consultando o Power BI…',
}

export const GENERIC_RUNNING_LABEL = 'Executando ação…'

/** Frase de "em andamento" para a função (genérica quando não há uma própria). */
export const runningLabelFor = (functionName: string): string =>
  RUNNING_LABELS[functionName] ?? GENERIC_RUNNING_LABEL
