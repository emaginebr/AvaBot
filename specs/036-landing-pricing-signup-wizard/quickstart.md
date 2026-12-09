# Quickstart: feature 036 (Homolog + Asaas Sandbox)

Pré-requisitos:
- homologação publicada com a migração `AddEmailVerification`;
- um e-mail real para receber o código;
- os cartões de teste do Sandbox (docs/PAYMENTS.md).

## 1. Página principal mais curta e com preços (US1)

1. Abra `https://homolog.avabot.net` a 1366×768.
2. No console, rode `document.documentElement.scrollHeight`. O valor deve ser ≤ 50% da medida antes da
   feature, registrada em `design/landing/README.md`.
3. Repita a 390×844, pelo modo dispositivo.
4. Clique em "Preços" no topo e confirme que a página rola até a tabela.
5. Confira os planos contra `/admin/plan`: nomes, preços mensal e anual, tokens, recursos e o item
   "Personalizado" no Max.
6. Clique em "Começar com Pro" e confirme que abre `/register?plano=pro&ciclo=monthly` com "Plano
   escolhido: Pro".

## 2. Cadastro com confirmação (US2)

1. Crie a conta. Deve abrir "Confirme seu e-mail", e o código deve chegar por e-mail.
2. Abra `/admin` em outra aba. A aba deve voltar para `/confirmar-email`.
3. Teste o código errado. Deve aparecer "Código inválido ou vencido." com as tentativas restantes. Na 5ª,
   deve pedir um novo código.
4. Teste o "Reenviar código": fica desabilitado por 60 s e depois envia de novo. O código anterior deixa
   de valer.
5. Teste o "Trocar e-mail": com um e-mail de outra conta, aparece 409; com um e-mail novo, chega um
   código novo.
6. Digite o código certo. Deve aparecer "E-mail confirmado!", o painel deve abrir o wizard e o e-mail de
   boas-vindas deve chegar só agora.
7. Saia e faça login com uma conta antiga, de antes da feature: ela entra direto, sem confirmação.

## 3. Wizard do primeiro agente (US3)

1. Logo depois de confirmar, o wizard deve abrir em `/admin/comecar` com o Pro já selecionado (vindo da
   página principal).
2. Em **Dados básicos**, informe o nome e clique em "Continuar". O agente é criado no Gratuito.
3. Para testar o Gratuito, use outra conta: selecione o Gratuito e clique em "Concluir". Deve aparecer o
   aviso "Agente … criado!" no painel do agente.
4. Para testar o pago: com o Pro e o cartão aprovado do Sandbox, o cabeçalho deve mostrar as 3 etapas, e
   o fim deve mostrar "Tudo pronto! Seu plano Pro está ativo.".
5. Com outra conta, escolha o Pro e pague com PIX. O wizard deve mostrar o QR Code, e "Ir para o painel"
   deve mostrar o plano "Aguardando pagamento".
6. Feche a aba no meio do wizard, depois de criar o agente. Ao voltar, o painel normal deve abrir, e
   `/admin/plan` deve oferecer a contratação.
7. Convite: aceite um convite com uma conta nova (cadastro → confirmação → convite). O wizard não deve
   abrir.
