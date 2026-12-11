---
name: pagamento-asaas
description: "Desenho completo de um sistema de pagamentos em .NET + React sobre o Asaas, agnóstico de projeto: checkout sem redirecionamento (PIX, boleto e cartão de crédito no próprio site), cartão salvo por token cifrado com consentimento, assinaturas recorrentes com upgrade/downgrade, webhook idempotente com conferência no provedor, conciliação em segundo plano, máquina de estados de pedidos e assinaturas, dados sensíveis (PCI/LGPD), provedor nunca exposto ao usuário final e nomes padronizados de secrets. Usa a skill dotnet-asaas para a camada de integração. Use para planejar, implementar ou revisar cobrança (avulsa ou recorrente) num projeto novo ou existente."
allowed-tools: Read, Grep, Glob, Bash, Write, Edit, Task, Skill
user-invocable: true
---

# pagamento-asaas — desenho do sistema de pagamentos

Esta skill descreve **o sistema de pagamentos inteiro**: regras de negócio, estados, fluxos, telas,
segurança, configuração e testes. A conversa HTTP com o provedor (DTOs, `IAsaasAppService`, erros,
validação da chave) **não** é repetida aqui: ela vem da skill **`dotnet-asaas`**, que deve ser carregada
antes de escrever o adaptador.

O padrão foi extraído de uma implementação em produção (planos com assinatura, pacotes avulsos, cartão
salvo, upgrade com crédito proporcional e conta congelada no atraso) e generalizado. Os nomes de
domínio abaixo são genéricos: troque `Order`, `Subscription`, `Plan` e `Product` pelos do projeto.

## Entrada

Contexto opcional em `$ARGUMENTS`, por exemplo: "só cobrança avulsa", "assinatura mensal e anual",
"sem boleto", "revisar a integração existente". Sem argumentos, desenhe e implemente o conjunto
completo: cobrança avulsa + assinatura + cartão salvo + webhook + conciliação.

## Princípios inegociáveis

1. **Nada é liberado antes da confirmação do provedor.** O que libera o produto é o pagamento
   confirmado e **conferido no provedor** (`GET payments/{id}`), nunca o retorno do navegador nem o
   corpo do webhook sozinho.
2. **Sem redirecionamento.** Nenhuma página do provedor é aberta, nem em nova aba nem em `iframe`. PIX
   (QR Code e copia e cola), boleto (linha digitável e PDF) e cartão (formulário) aparecem no próprio
   site. Por isso **cartão de débito fica de fora** (no Asaas ele exige a fatura hospedada).
3. **Cartão: só o token, cifrado, com consentimento.** Número, validade e CVV passam pela API na mesma
   requisição e são descartados. O que fica é o `creditCardToken` cifrado (AES-GCM), a bandeira e o
   final, e só com a caixa "Salvar este cartão" marcada.
4. **O provedor é invisível para o usuário final.** O nome do provedor existe só no servidor, na camada
   de integração (Infra) e na configuração. Telas, emails, mensagens de erro, rotas públicas, respostas
   da API, ids devolvidos, URLs e o bundle do frontend são neutros. Motivo: uma falha divulgada no
   provedor não pode apontar para este sistema como alvo. Detalhes em
   [references/seguranca-e-secrets.md](references/seguranca-e-secrets.md#provedor-invisível).
5. **Exatamente uma vez.** Cada pagamento é aplicado uma única vez (`applied_at` + `UPDATE` atômico),
   cada aviso é processado uma única vez (índice único no id do evento) e cada pedido tem no máximo uma
   cobrança ativa.
6. **Aviso perdido não é dinheiro perdido.** Um `BackgroundService` de conciliação relê as cobranças
   pendentes e corrige o que o webhook não trouxe.
7. **Dinheiro em `decimal`**, arredondado no centavo, e o valor cobrado **gravado no pedido** (mudar o
   preço depois não altera pedidos feitos).
8. **Pagamento desligável.** Sem a chave de API, o sistema sobe com o pagamento desligado: as rotas que
   cobram respondem `503`, e o que não cobra (leitura, downgrade, cancelamento) continua funcionando.

## Arquitetura

Camadas da skill `dotnet-architecture`; o adaptador do provedor segue a `dotnet-asaas`.

```text
{Project}.DTO
├── Settings/AsaasSettings.cs          (dotnet-asaas)  ← só servidor
├── Settings/PaymentsSettings.cs       regras de negócio (mínimo, prazos, períodos)
├── Asaas/AsaasDtos.cs                 (dotnet-asaas)  ← nunca sai da API
└── PaymentDTOs.cs                     contratos neutros do checkout (PaymentInfo, PaymentCheckoutInfo...)
{Project}.Domain/Models
├── Order.cs  Subscription.cs  PaymentEvent.cs  UserSavedCard.cs
{Project}.Infra.Interfaces
├── AppServices/IAsaasAppService.cs    (dotnet-asaas)
├── AppServices/ISecretProtector.cs    AES-GCM para o token do cartão
└── Repository/I*Repository.cs
{Project}.Infra
├── AppServices/AsaasAppService.cs     (dotnet-asaas)  ← único lugar que fala com o provedor
├── AppServices/AesGcmSecretProtector.cs
└── Repository/*.cs  (+ migração)
{Project}.Application/Services/Payments
├── PaymentCustomerService      cliente no provedor (um por usuário, criado uma vez)
├── CheckoutService             cobrança avulsa (PIX, boleto, cartão, cartão salvo)
├── SubscriptionCheckoutService assinatura nova, upgrade e troca de ciclo
├── SubscriptionService         downgrade agendado, cancelamento, troca do cartão
├── SavedCardService            tokenização, gravação, uso e remoção do cartão salvo
├── PaymentApplyService         aplica um pagamento confirmado (uma vez, numa transação)
├── PaymentWebhookService       idempotência, conferência e roteamento dos avisos
├── PaymentQueryService         situação do pedido para o polling da tela
├── PaymentReconciliationService BackgroundService: pendentes, renovações, prazos
└── PaymentCardRules / CpfCnpj  validação (Luhn, validade, CVV, DV do documento)
{Project}.API
├── Controllers/PaymentWebhookController.cs   rota neutra: POST /api/webhooks/payments
├── Controllers/CheckoutController.cs, SubscriptionController.cs, OrderController.cs, AccountBillingController.cs
├── Validators/*.cs                           FluentValidation, mensagens fixas
└── Filters/SensitivePayloadAttribute.cs      400 com mensagem fixa nas rotas com cartão/CPF
frontend/src
├── Services/PaymentService.ts  types/payment.ts  hooks/useCheckout.ts usePaymentStatus.ts useSavedCard.ts
├── pages/CheckoutPage.tsx      wizard de checkout em página própria
└── components/payments/        CreditCardForm, SavedCardOption, PixPanel, BoletoPanel, OrderSummary...
```

A camada Application **nunca** recebe nem devolve DTOs do provedor para fora: ela traduz para os DTOs
neutros. Os controllers não conhecem o provedor (exceto o do webhook, que recebe o corpo dele e o passa
adiante).

## Mapa das referências

| Arquivo | Conteúdo |
|---|---|
| [references/modelo-de-dados.md](references/modelo-de-dados.md) | tabelas, colunas, índices e as máquinas de estado do pedido e da assinatura |
| [references/fluxos.md](references/fluxos.md) | checkout PIX/boleto/cartão, cartão salvo, assinatura, upgrade com crédito, downgrade, cancelamento, renovação, atraso, webhook e conciliação |
| [references/api-e-erros.md](references/api-e-erros.md) | rotas, contratos JSON, códigos de erro e mensagens fixas |
| [references/frontend.md](references/frontend.md) | checkout sem redirecionamento, formulário do cartão, polling, cartão salvo, textos neutros |
| [references/seguranca-e-secrets.md](references/seguranca-e-secrets.md) | provedor invisível, dados sensíveis, nomes padronizados dos secrets, pipelines e configuração |
| [references/testes.md](references/testes.md) | testes unitários, teste de vazamento e roteiro no Sandbox |

Leia a referência da etapa antes de implementá-la.

## Ordem de implementação

1. **Antes de tudo**: leia a solução e a constitution do projeto. Se já houver pagamento, evolua o que
   existe (veja "Revisar uma integração existente" abaixo).
2. **Adaptador**: carregue a skill `dotnet-asaas` (`Skill: dotnet-asaas`) e implemente as seções dela:
   `AsaasSettings` validado na subida, DTOs, `IAsaasAppService`/`AsaasAppService`, `AddHttpClient`,
   mapeamento de erros. Inclua `TokenizeCreditCardAsync`, cobrança com `creditCardToken`,
   `UpdateSubscriptionAsync` (`nextDueDate`, `value`, `updatePendingPayments`) e
   `UpdateSubscriptionCreditCardAsync`.
3. **Configuração e secrets** com os nomes padronizados
   ([seguranca-e-secrets.md](references/seguranca-e-secrets.md#secrets-padronizados)).
4. **Modelo de dados** e migração ([modelo-de-dados.md](references/modelo-de-dados.md)).
5. **Cliente do pagador** (`PaymentCustomerService`) e CPF/CNPJ no cadastro do usuário.
6. **Cobrança avulsa** + `PaymentApplyService` + polling (`GET orders/{id}/payment`).
7. **Webhook** (rota neutra, token em tempo constante, idempotência, conferência) e **conciliação**.
8. **Cartão salvo** (tokenização, gravação condicionada, uso, remoção, apagamento automático).
9. **Assinatura** (primeira cobrança, ativação, renovação, atraso, cancelamento, upgrade e downgrade).
10. **Frontend** ([frontend.md](references/frontend.md)).
11. **Testes** ([testes.md](references/testes.md)), incluindo o teste de vazamento de cartão.
12. **Documentação** do projeto (`docs/PAYMENTS.md`, pelo agente `analyst`) sem chaves nem dados reais.

Distribuição entre agentes, quando o projeto usa os agentes padrão: backend → `dotnet-developer`;
frontend → `frontend-react-developer`; testes → `qa-developer`; secrets e pipelines → `devops-engineer`;
docs → `analyst`.

## Decisões padrão (mude só se o projeto pedir)

| Tema | Padrão |
|---|---|
| Formas | `pix`, `boleto`, `credit_card` (à vista, sem parcelamento); sem débito |
| Validade do PIX avulso | 24 horas |
| Vencimento do boleto | hoje + 3 dias corridos |
| Valor mínimo por cobrança | R$ 5,00 (mínimo do Asaas); produto abaixo disso aparece indisponível |
| Quem paga | só o dono da conta/recurso; membros veem situação e histórico, sem botões |
| Cliente no provedor | um por usuário, criado no 1º pagamento, com `notificationDisabled: true` (os emails são do sistema, não do provedor) |
| Cartão salvo | um por usuário, da conta (não do recurso); salvar outro substitui |
| Assinatura | uma ativa ou em atraso por recurso; `MONTHLY` ou `YEARLY`; renovação cobrada pelo provedor |
| Período do plano | 30 dias a partir da confirmação; anual = 12 períodos; próxima cobrança reposicionada a cada pagamento |
| Upgrade / troca para anual | assinatura nova; 1ª cobrança = preço cheio − crédito proporcional (mínimo R$ 5,00); vale na confirmação |
| Downgrade / troca para mensal | agendado para o fim do período pago, sem cobrança agora |
| Cancelamento | apaga a assinatura no provedor; o plano vale até o fim do período pago |
| Atraso | recurso **congelado** (para de funcionar, dados guardados) até o pagamento; sem queda automática para o gratuito |
| Conciliação | 1ª rodada 1 min após subir; depois a cada 10 min; rotina diária a partir das 06:00 UTC |
| Polling da tela | a cada 3 s, por até 30 min |
| Fuso das datas de negócio | `America/Sao_Paulo` (datas de Brasília) |

## Revisar uma integração existente

Confira, nesta ordem, e corrija o que faltar:

1. O pedido é liberado só depois de `GET payments/{id}` conferir situação **e valor**?
2. O webhook valida o token em tempo constante antes de ler o corpo, é idempotente e sempre responde
   `200` depois de autenticado?
3. Há conciliação para avisos perdidos?
4. Algum dado de cartão (número, CVV, validade, token em claro) aparece em banco, log, exceção, cache,
   resposta, estado global do frontend ou `localStorage`?
5. O nome do provedor, ids dele (`pay_`, `cus_`, `sub_`), URLs dele ou mensagens dele chegam ao
   navegador, a emails ou a rotas públicas?
6. Os secrets seguem os nomes padronizados e a pipeline recusa chave do ambiente errado?
7. Há trava contra clique duplo (uma cobrança ativa por pedido) e `applied_at` atômico?

## Proibido

- Liberar produto pelo retorno do navegador ou pelo corpo do webhook sem conferir no provedor.
- Redirecionar ou embutir página do provedor (checkout hospedado, fatura, `iframe`, SDK JS do provedor).
- Gravar, logar, cachear ou devolver número do cartão, CVV, validade ou token em claro.
- Salvar cartão sem consentimento explícito (caixa desmarcada por padrão).
- Citar o provedor em telas, emails, mensagens de erro, rotas públicas, nomes de campos de resposta,
  comentários do frontend ou textos legais exibidos no produto; devolver ids ou URLs do provedor.
- Repassar a mensagem de erro original do provedor ao cliente (use mensagens fixas por código).
- Chave ou token no código ou em `appsettings*.json` versionado; chave de produção fora de produção.
- `double`/`float` para dinheiro; recalcular o valor de um pedido já criado.
- Responder não-2xx a um aviso autenticado (pausa a fila de webhooks do provedor).
- Testes automatizados contra a conta de produção.

## Checklist final

- [ ] Adaptador da `dotnet-asaas` com validação na subida (chave × ambiente, token do webhook, HTTPS)
- [ ] Secrets com os nomes padronizados, opcionais, validados na pipeline; pagamento desligável
- [ ] Tabelas de pedido, assinatura, eventos e cartão salvo com os índices únicos
- [ ] Cliente do pagador reaproveitado; CPF/CNPJ validado pelo DV e sempre mascarado
- [ ] PIX, boleto e cartão no próprio site, sem redirecionamento; PDF do boleto servido pela própria API
- [ ] Cartão salvo: consentimento, tokenização, token cifrado, uso sem CVV, remoção e apagamento automático
- [ ] Liberação só na confirmação conferida; `applied_at` atômico; valor divergente vai para revisão
- [ ] Webhook neutro, autenticado, idempotente, sem logar o corpo
- [ ] Conciliação de pendentes, renovações, vencimentos e fim de assinaturas
- [ ] Assinatura: ativação, renovação, atraso congelado, cancelamento, upgrade com crédito e downgrade agendado
- [ ] Frontend com dados do cartão só em estado local, polling e textos neutros
- [ ] Teste de vazamento (número, CVV e token) em logs, banco e respostas
- [ ] Roteiro do Sandbox executado em homologação; webhook cadastrado no Sandbox e na produção
