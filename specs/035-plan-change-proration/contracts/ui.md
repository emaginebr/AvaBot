# UI Contract: Pacote mínimo, upgrade proporcional e downgrade no fim do período

Textos em pt-BR. O ux-designer detalha em `specs/035-plan-change-proration/design/`.

## Pacotes

O seletor de pacotes (página "Tokens" e checkout) mostra 2, 5 e 10 milhões.

## Wizard de plano: selo e resumo

O selo é calculado pela prévia (`changeKind`) e aparece no passo do plano e no resumo do pedido.

| Selo | Texto do resumo | Botão final |
|---|---|---|
| **Upgrade** | "Cobrança agora, com desconto do que resta do plano atual. O {plano} começa assim que o pagamento for confirmado." | fluxo de pagamento atual |
| **Troca para anual** | igual ao upgrade, com o ciclo | pagamento |
| **Downgrade** | "Sem cobrança agora. Seu plano continua {atual} até {vencimento}. Depois, a cobrança do {novo} ({valor}) é gerada e ele passa a valer quando for pago." + "Você vai perder: {recursos}. Os tokens restantes do plano atual expiram na troca." | "Agendar troca para {data}" (sem etapa de pagamento) |
| **Troca para mensal** | igual ao downgrade | "Agendar troca para {data}" |
| **Cancelar plano pago** | "Seu plano continua {atual} até {data}. Depois, o agente passa ao Gratuito." + o que será desligado | "Cancelar plano" |
| **Plano atual** | opção desabilitada | — |

## Resumo do upgrade (`OrderSummary`)

```
Business (mensal)                                R$ 399,00
Crédito do plano atual (20 de 30 dias não usados)   − R$ 132,66
Total a pagar                                    R$ 266,34
As próximas cobranças serão de R$ 399,00.
```

Com `minimumApplied`, aparece a nota "O valor mínimo de cobrança é R$ 5,00.".

## Página "Plano"

Downgrade agendado: "Muda para {plano} em {data}", com "Desfazer". Renovação paga aguardando:
"Pagamento confirmado. O {plano} passa a valer em {data}."

## Histórico de compras

A coluna "Valor" mostra "R$ 266,34" e, abaixo, "crédito de R$ 132,66" quando houver crédito.
