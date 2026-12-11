# Testes

Unitários via `qa-developer` / `dotnet-test` (xUnit + Moq + FluentAssertions); testes de API externa via
`dotnet-test-api`. O adaptador do provedor é testado conforme a seção 10 da `dotnet-asaas`. **Nunca**
rode testes automatizados contra a conta de produção.

## Unitários obrigatórios

| Alvo | Casos |
|---|---|
| `PaymentCardRules` / `CpfCnpj` | Luhn, validade (mês corrente vale), CVV 3/4, CEP, telefone, DV de CPF e CNPJ, máscara |
| Preço | arredondamento `AwayFromZero`, mínimo, produto indisponível |
| `PlanPeriod.Compute` | pago em dia, atrasado, anual, upgrade, downgrade (testes de tabela com datas de Brasília) |
| Crédito proporcional | dia da contratação (29/30), 10º dia, período não iniciado, congelado = 0, mínimo aplicado |
| `PaymentApplyService` | aplica uma vez (`applied_at`), valor divergente → `review`, estado final não muda, estorno |
| Webhook | sem token / token errado → `401` sem chamar o serviço; duplicado → processado uma vez; corpo inválido → `200`; evento desconhecido → `ignored`; sempre `200` depois de autenticado |
| Conferência | aviso "pago" com cobrança pendente no provedor não libera |
| Cartão salvo | salva só aceita; recusa imediata não salva; tokenização falha → compra segue com `cardSaved=false`; uso com cliente divergente apaga; recusa com salvo mantém; pedido que salvou recusado depois apaga só se ainda for o mesmo |
| Assinatura | 1ª cobrança, ativação, renovação, atraso congela, cancelamento até `ends_at`, upgrade `Replaced`, downgrade agendado, `apply_at` |
| Conciliação | pendente recuperado, erro num item não para os outros, sem chave roda só o local |
| Clique duplo | pedido pendente igual → `409 payment_pending` |
| Pagamento desligado | rotas que cobram → `503`; leitura e downgrade funcionam |

## Teste de vazamento (obrigatório)

Rode o checkout com o cartão de teste e, com um `ILogger` de captura e o repositório em memória,
verifique que **o número, o CVV e o token** não aparecem:

- em nenhuma mensagem de log capturada (incluindo exceções);
- em nenhuma entidade gravada (exceto o token **cifrado** na tabela do cartão salvo);
- em nenhuma resposta serializada da API;
- em `ToString()` dos DTOs.

Inclua também uma verificação de **neutralidade**: as respostas serializadas do checkout, da
assinatura e do histórico não contêm o nome do provedor, os prefixos `pay_`, `cus_`, `sub_`, `evt_`
nem o domínio dele.

## Roteiro no Sandbox (homologação)

Pré-requisitos: conta Sandbox, secrets `<APP>_HOMOLOG_PAYMENT_*`, webhook cadastrado com a URL de
homologação, deploy feito. Cartões de teste do Sandbox: aprovado `5162 3062 1937 8829` (ou outro da
documentação do provedor), recusado `5184 0197 4037 3151`.

| # | Cenário | Esperado |
|---|---|---|
| 1 | Preços | valores do catálogo; produto abaixo do mínimo indisponível |
| 2 | PIX avulso | QR e código; confirmar no Sandbox; em até 10 s "Pagamento confirmado" e email |
| 3 | Aviso repetido | reenviar pelo Sandbox não libera de novo |
| 4 | Cartão aprovado | liberado na hora, sem página externa, "Cartão •••• final" no histórico |
| 5 | Cartão recusado | mensagem fixa, nada liberado, "Recusada" |
| 6 | Boleto | linha digitável e PDF baixado pela própria API; confirmar libera |
| 7 | Assinatura com cartão | ativa na hora |
| 8 | Assinatura com PIX | só muda depois da confirmação |
| 9 | Upgrade | crédito proporcional correto; depois da confirmação o valor volta ao cheio no provedor |
| 10 | Downgrade | agendado, sem cobrança; renovação paga antes só vale no vencimento |
| 11 | Cancelamento | "Cancelada — vale até ..."; sem cobranças pendentes no Sandbox |
| 12 | Atraso | recurso congelado, aviso e email; pagar reativa |
| 13 | Webhook sem token | `401` |
| 14 | Salvar cartão | caixa desmarcada por padrão; marcada: "Cartão salvo..." e token cifrado no banco |
| 15 | Usar cartão salvo | "Pagar R$ X com Bandeira •••• final" aprova sem digitar |
| 16 | Remover / trocar CPF | volta a pedir o cartão completo |
| 17 | Vazamento | número, CVV e token ausentes nos logs e no banco |
| 18 | Neutralidade | DevTools: nenhuma requisição ao domínio do provedor, nenhuma resposta com o nome ou ids dele; emails sem o nome |
| 19 | Pagamento desligado | sem secrets: "Pagamento indisponível no momento."; downgrade e cancelamento funcionam |
| 20 | Membro | vê histórico e assinatura, sem botões |

Busca de vazamento nos logs (troque pelo cartão usado):

```bash
kubectl -n <namespace> logs deploy/<api> | grep -E "<numero-do-cartao>|ccv|creditCardToken"
```
