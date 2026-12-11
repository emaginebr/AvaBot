# Integração do AvaBot com o Power BI

## O que a integração faz

Com o Power BI ligado, o agente responde perguntas com **dados reais dos seus relatórios**: vendas do
mês, metas, indicadores, rankings. O próprio agente decide quando consultar os dados e monta a
consulta sozinho, a partir da estrutura do conjunto de dados (tabelas, colunas e medidas). Quando a
pergunta não envolve dados, ele continua respondendo com a base de conhecimento.

## Planos com Power BI

A integração com o Power BI está nos planos **Business + BI** (R$ 990 por mês) e **Max** (R$ 2.500
por mês).

## O que é preciso para conectar

No Microsoft Entra ID (antigo Azure AD) da sua empresa:
1. Um **aplicativo registrado** com um segredo (client secret). Anote o Directory (tenant) ID, o
   Application (client) ID e o valor do segredo.

No Power BI:
2. No portal de administração, libere para o aplicativo as opções *Service principals can use
   Fabric/Power BI APIs* e *Dataset Execute Queries REST API*.
3. No workspace, dê ao aplicativo o papel **Contributor** (ou permissão Build em cada conjunto de
   dados). Com o papel Viewer, as consultas falham.

## Como configurar no painel

1. Abra **Power BI** no menu do agente e informe as credenciais do aplicativo.
2. Use **Testar conexão** para conferir o acesso.
3. Escolha o workspace e vincule os conjuntos de dados (datasets) que o agente pode consultar.
4. Gere o schema de cada dataset e, se quiser, descreva tabelas e colunas para o agente entender
   melhor os dados.
5. Ligue a opção **Power BI ativo**.

As credenciais são guardadas cifradas e nunca são exibidas de novo.

## Acompanhamento das consultas

Todas as consultas feitas pelo agente ao Power BI ficam registradas no painel, com a pergunta, a
consulta executada e o resultado, para conferência.

## Cuidados

- Se o segredo do aplicativo expirar no Entra ID, as consultas começam a falhar até um novo segredo
  ser informado.
- Alguns modelos publicados em formatos novos do Power BI podem não aceitar consultas pela API; o
  **Testar conexão** mostra isso antes de colocar o agente em uso.
- As consultas ao Power BI consomem tokens de IA como qualquer outra resposta.
