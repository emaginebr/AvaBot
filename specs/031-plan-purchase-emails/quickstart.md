# Quickstart: Emails e histórico de compras

Validação em homologação (`https://homolog.avabot.net`), depois do deploy, com o envio de email ligado.

1. Agente A no Basic mensal → trocar para Business mensal.
   - O dono recebe o email "Upgrade de plano: A agora está no plano Business", com R$ 990,00 por mês,
     "Recursos liberados" e "Nenhuma cobrança foi feita".
2. Trocar para Business anual: email "Troca de ciclo" com o valor anual.
3. Trocar para Basic e confirmar a perda de recursos: email "Downgrade de plano" com os recursos
   desligados.
4. Comprar 5 milhões de tokens: email "Tokens adicionados ao agente A", com a quantidade e o saldo avulso.
5. Página de plano, cartão "Histórico de compras":
   - mostra as 4 linhas na ordem, mais as trocas antigas com valor "—";
   - os tokens aparecem com "—" no valor;
   - todas as linhas dizem "Sem cobrança".
6. "Ver todas as compras" → `/admin/purchases`:
   - mostra as compras de todos os agentes, com a coluna Agente;
   - o filtro por agente funciona e fica na URL.
7. Membro não dono do agente A:
   - vê o histórico de A e não recebe nenhum email;
   - depois de sair do agente, as compras de A somem da página "Compras" dele.
8. Trocar para o mesmo plano e ciclo: não sai email e o histórico não muda.
