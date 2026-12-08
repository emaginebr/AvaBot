# Contrato de UI: Histórico de compras

## Componente comum `PurchaseHistoryTable`

Tabela (`DataTable` do painel) com as colunas:

| Coluna | Conteúdo |
|---|---|
| Data | `08/12/2026 10:00` |
| Agente | Só na página da conta. |
| Tipo | Badge com o rótulo:<br>Upgrade (verde)<br>Downgrade (âmbar)<br>Troca de ciclo (neutro)<br>Tokens avulsos (azul) |
| Descrição | Exemplos:<br>"Basic → Business, mensal"<br>"Pro, mensal → anual"<br>"5.000.000 tokens" |
| Valor | `R$ 990,00`, `R$ 0,00` (Gratuito) ou "—" |
| Por | Nome de quem fez. |
| Pagamento | Badge neutro "Sem cobrança". |

- Paginação de 20 linhas, com "Anterior" e "Próxima" e o texto "1–20 de 43".
- Vazio: "Nenhuma compra ainda. Trocas de plano e tokens avulsos aparecem aqui."
- Erro: `ErrorState` com "Tentar de novo".
- Nota abaixo da tabela: "A cobrança ainda não está ativa: nenhuma compra foi cobrada."

## Página de plano (`/admin/plan`)

O cartão "Histórico" (trocas de plano) dá lugar ao cartão **"Histórico de compras"**:
- subtítulo "Trocas de plano e tokens avulsos deste agente.";
- `PurchaseHistoryTable` sem a coluna Agente;
- link "Ver todas as compras" para `/admin/purchases`.

O cartão de tokens avulsos continua igual.

## Página nova "Compras" (`/admin/purchases`)

- Item **"Compras"** no menu, no grupo da conta, ao lado de "Minha conta", com ícone `card`. Não exige
  agente selecionado.
- Título "Compras"; subtítulo "Trocas de plano e tokens avulsos de todos os seus agentes."
- Filtro "Agente": select com "Todos os agentes" e os agentes do usuário. A escolha fica na URL
  (`?agentId=`).
- `PurchaseHistoryTable` com a coluna Agente.
