# Quickstart: Segurança configurável por agente

1. **Menu**: com um agente selecionado, o item "Segurança" aparece depois de "Aparência" e abre `/admin/security` com 3 cartões. A página "Tokens" não tem mais o teto nem os bloqueios, e mostra o atalho.
2. **Limite por agente**: como dono, mude "Conversas novas por hora, da mesma origem" para 3 e salve. Abra 3 conversas do mesmo navegador no chat do agente: a 4ª é recusada ("Muitas conversas iniciadas..."). Outro agente da conta continua aceitando 20.
3. **Voltar ao padrão**: clique em "Voltar ao padrão (20)"; o selo "Padrão" volta e a 4ª conversa passa.
4. **Faixa**: tente salvar 0 e 501; a API responde 400 com a faixa e nada muda.
5. **Membro**: entre como membro; os campos aparecem desabilitados e o PUT responde 403.
6. **Registro**: `select setting, old_value, new_value from avabot_agent_security_changes where agent_id = <id> order by created_at desc;` mostra as alterações dos passos 2 e 3.
7. **MCP**: `obter_agente` traz `chatLimits` com `sessions_per_hour_per_origin` alterado e os demais com `isDefault: true`.
