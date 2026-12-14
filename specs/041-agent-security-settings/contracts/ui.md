# Contrato de UI: página "Segurança"

- **Menu**: grupo "Agentes", item "Segurança" (ícone `shield`), logo depois de "Aparência", rota `/admin/security`, exige agente selecionado.
- **Cabeçalho**: título "Segurança"; descrição "Limites do atendimento, teto diário de tokens e perguntas bloqueadas."
- **Cartão "Limites do atendimento"**: uma linha por limite, com rótulo, ajuda curta, campo numérico (min/max da faixa), selo "Padrão" quando `isDefault`, "Salvar" e "Voltar ao padrão (N)". Membro: campos desabilitados e o texto "Só o dono do agente altera os limites."

  | key | Rótulo | Ajuda |
  |---|---|---|
  | questions_per_minute | Perguntas por minuto, por conversa | No site. Acima disso, o visitante espera um pouco. |
  | questions_per_session | Perguntas por conversa | No site. Depois disso, é preciso abrir outra conversa. |
  | sessions_per_hour_per_origin | Conversas novas por hora, da mesma origem | Visitantes da mesma rede dividem este limite. |
  | connections_per_origin | Conexões ao mesmo tempo, da mesma origem | Abas abertas com o chat, da mesma rede. |
  | messages_per_minute_per_contact | Mensagens por minuto, por contato | No Telegram e no WhatsApp. |

- **Cartão "Teto diário de tokens"**: o mesmo conteúdo do teto da feature 040 (consumo de hoje, aviso de teto atingido, percentual com Salvar/Voltar ao padrão).
- **Cartão "Perguntas bloqueadas"**: o mesmo resumo da feature 040 (hoje e últimos 30 dias, por motivo e canal).
- **Página "Tokens"**: sem os dois blocos; um aviso "O teto diário e os limites do atendimento ficam em Segurança." com link para `/admin/security`.
- **Toasts**: "Limite salvo", "Limite voltou ao padrão", "Teto diário salvo", e a mensagem da API em erro.
