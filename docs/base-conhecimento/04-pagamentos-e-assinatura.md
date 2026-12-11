# Pagamentos, assinatura e troca de plano no AvaBot

## Formas de pagamento

| Forma | Como funciona | Prazo | Quando libera |
|---|---|---|---|
| PIX | QR Code e código "copia e cola" | válido por 24 horas | em segundos, na confirmação |
| Boleto | linha digitável e PDF para baixar | vence em 3 dias corridos; compensação em até 3 dias úteis | na compensação |
| Cartão de crédito | preenchido no próprio painel ou cartão salvo | à vista, sem parcelamento | na hora, se aprovado |

- **Cartão de débito não é aceito** por enquanto.
- O pagamento é feito **dentro do painel do AvaBot**, sem ser levado para outro site.
- No primeiro pagamento, é pedido o **CPF ou CNPJ** do pagador (exigência do meio de pagamento).
- Nada é liberado antes do pagamento confirmado: o plano ou os tokens entram só depois da confirmação.
- **Só o dono do agente** faz pagamentos, assina, cancela e troca o cartão. Os demais membros veem o
  histórico e a situação.

## Assinatura dos planos pagos

Os planos pagos funcionam por **assinatura recorrente**, mensal ou anual. A cobrança se renova
sozinha a cada período, e a próxima cobrança vence no fim do período pago. Pagando até essa data, o
plano continua sem interrupção.

## Cartão de crédito salvo

Com o seu consentimento, o cartão de crédito pode ficar salvo na conta para comprar tokens, assinar,
fazer upgrade e trocar o cartão da assinatura sem digitar tudo de novo. A AvaBot **não guarda o
número, o CVV nem a validade** do cartão: fica guardado apenas um código seguro do meio de pagamento,
cifrado, com a bandeira e os 4 últimos dígitos. É um cartão salvo por conta, e ele pode ser removido
em **Minha conta**.

## Subir de plano (upgrade)

- O upgrade (ou a troca de mensal para anual) é cobrado na hora e o plano novo vale assim que o
  pagamento é confirmado, com um período novo de 30 dias e a cota cheia de tokens do plano novo.
- Os dias não usados do período já pago viram **crédito proporcional**, descontado só na primeira
  cobrança do plano novo. As cobranças seguintes voltam ao valor cheio.
- O dia em que o período começou e o dia da troca contam como usados. O valor mínimo da cobrança é
  R$ 5,00.
- Exemplo: quem pagou o Pro (R$ 199) e no mesmo dia sobe de plano tem 29 dos 30 dias como crédito:
  R$ 192,36 de desconto na primeira cobrança do plano novo.
- Os tokens comprados não mudam com a troca de plano.

## Descer de plano (downgrade)

- O downgrade para outro plano pago (ou a troca de anual para mensal) **vale só no fim do período
  pago**. Até lá, o plano atual continua com todos os recursos e tokens.
- Não há cobrança na hora: a renovação seguinte já é cobrada com o valor do plano menor.
- Antes de confirmar, o painel mostra quais recursos serão desligados (por exemplo, Telegram ou Power
  BI). **As configurações ficam guardadas** e voltam a funcionar se você subir de plano de novo.
- Escolher novamente o plano atual desfaz o downgrade agendado.

## Cancelar a assinatura ou voltar para o Gratuito

Trocar para o Gratuito cancela a assinatura: nada mais é cobrado, e o plano pago continua valendo
até o fim do período já pago. No Gratuito, o agente passa a aparecer como "Ava", com a imagem padrão;
o nome e a imagem escolhidos ficam guardados e voltam se você contratar um plano pago de novo. O
endereço público do agente não muda.

## O que acontece se a renovação não for paga (conta congelada)

Se o plano pago vence sem pagamento, o agente fica **congelado**:
- ele para de responder em todos os canais (site, widget, chat do painel, Telegram, WhatsApp e MCP);
- o painel continua acessível e mostra o aviso com o botão **"Pagar agora"** para o dono;
- configuração, base de conhecimento, integrações e tokens comprados **continuam guardados**;
- ao pagar, o agente volta **na hora**, com um período novo de 30 dias a partir do pagamento e um lote
  novo de tokens do plano.

Se preferir, o dono pode cancelar a assinatura ou trocar para o Gratuito: com a conta congelada, a
troca vale na hora e o agente volta a funcionar como Gratuito.

## Histórico de compras e e-mails

A página **Plano** mostra o histórico de compras do agente (trocas de plano, renovações e pacotes de
tokens, com o valor pago). O dono recebe e-mails de aviso: na troca de plano, em cada renovação paga,
na compra de tokens (com a validade), no cancelamento e no atraso de pagamento.
