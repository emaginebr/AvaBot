# Contrato de UI — Feature 039

## Página de edição do agente (`AgentFormPage`, só no modo edição)

Nova seção **"Aparência e instalação"**, abaixo dos dados do agente:

1. **Instalar no seu site**
   - Texto: "Copie o código abaixo e cole antes de `</body>` em todas as páginas onde o agente deve
     aparecer. A aparência é sempre a definida aqui."
   - Caixa somente leitura, fonte monoespaçada, com o código de instalação (origem = a do painel).
   - Botão **"Copiar"** → toast "Código copiado". Sem permissão da área de transferência: seleciona o
     texto e mostra "Selecione e copie o código".
   - Visível a todos os membros.
2. **Aparência** (editável por quem pode editar o agente; demais veem desabilitado)
   - **Cor do chat**: seletor de cor + campo `#RRGGBB` + 6 sugestões (azul atual `#3668fc`, verde
     `#16a34a`, verde-azulado `#0f766e`, roxo `#7c3aed`, vinho `#9f1239`, grafite `#1f2937`) +
     "Restaurar padrão".
   - **Estilo do avatar**: três cartões com miniatura — "Grande", "Pequeno", "Redondo".
   - **Permitir que o visitante feche o agente**: interruptor. Ajuda: "Mostra um × no avatar. Fechado,
     o agente só volta numa nova visita."
   - **Mensagem do balão**: campo com contador `n/120`, placeholder "Olá! Como posso ajudar?".
   - **Imagem**: o `AgentImageField` existente (galeria com as 8 imagens prontas, regras de plano
     atuais).
3. **Prévia**: quadro que simula uma página, com o avatar no estilo escolhido, o balão, o × (se
   ligado) e um botão "Abrir conversa" que mostra o cabeçalho e uma mensagem do visitante na cor
   escolhida. Atualiza a cada mudança, sem salvar.
4. Salvar usa o botão "Salvar" atual do formulário (`PUT agents/{id}`).

## Widget no site

| Estilo | Computador | Celular |
|---|---|---|
| Grande | ilustração 220 px (atual) | 110 px |
| Pequeno | ilustração 120 px | 80 px |
| Redondo | círculo 64 px, borda na cor | círculo 56 px |

- **×** (com `allowClose`): botão 24 px no canto superior do avatar, `aria-label="Fechar assistente"`.
  Fecha avatar, balão e janela de conversa; não volta na mesma sessão do navegador.
- Cabeçalho, mensagens do visitante, botão enviar e foco usam a cor; texto sobre ela claro ou escuro
  pelo contraste.

## Página de chat (`/chat/{slug}`)

Usa a cor do agente; sem estilo de avatar nem ×.

## Textos fixos

| Situação | Texto |
|---|---|
| Copiar com sucesso | "Código copiado" |
| Cópia bloqueada | "Selecione e copie o código" |
| Cor inválida | "Cor inválida. Use o formato #RRGGBB." |
| Mensagem longa | "A mensagem do balão deve ter até 120 caracteres." |
