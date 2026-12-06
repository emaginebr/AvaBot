# Quickstart: validar membros, convites e suspensão

Pré-requisitos: API e frontend rodando com banco. Isso só funciona no WSL2 ou num ambiente com
PostgreSQL. Nesta máquina rodam só os testes unitários.

## 1. Testes unitários (Windows)

```powershell
cd backend
dotnet build AvaBot.sln
dotnet test AvaBot.Tests
```

Os testes novos cobrem:
- acesso de membro e de quem não é membro (repositório e services);
- suspensão só pelo dono;
- convite: criar, renovar, aceitar, email diferente, expirado, cancelado, já membro;
- remoção e saída de membros, incluindo o dono protegido;
- exclusão inexistente.

## 2. Migração

1. Antes de subir: anote `SELECT agent_id, owner_user_id FROM avabot_agents`.
2. Suba a API, que aplica a migração `AddAgentMembersAndInvites`.
3. Confira que a quantidade de linhas e os pares batem com o passo 1:

   ```sql
   SELECT agent_id, user_id FROM avabot_agent_members ORDER BY agent_id
   ```

## 3. Fluxo de convite (painel)

1. Entre como A (dono). Abra Agentes > (agente) > **Membros**, informe `b@exemplo.com` e clique em
   **Gerar convite**. O link aparece com o botão **Copiar** e nenhum email é enviado.
2. Numa janela anônima, abra o link. Aparecem o nome do agente e quem convidou. Clique em **Criar
   conta**: o email vem preenchido. Cadastre e volte ao convite, depois clique em **Aceitar**.
3. B vê o agente na lista com o selo **Compartilhado**. Ele edita o prompt e envia um documento, e
   as duas ações funcionam.
4. Abra o mesmo link de novo: aparece "Convite inválido ou expirado".
5. Gere outro convite para `c@exemplo.com` e abra o link logado como B: o aceite é recusado
   (email diferente).

## 4. Suspensão

1. Como B (membro), confira que não há **Suspender**. Pelo MCP com chave de B,
   `definir_agente_ativo(active=false)` → erro "Só o dono do agente pode suspendê-lo".
2. Como A, clique em **Suspender**. O chat `/chat/<slug>` mostra agente indisponível e o Telegram não
   responde. No painel, o agente aparece como **Suspenso**, com documentos e conversas intactos.
3. Como A, clique em **Reativar**. O agente volta a atender.

## 5. Exclusão removida

- Não há botão **Excluir** na lista nem nas configurações.
- `DELETE /agents/{id}` não existe mais e responde 404 ou 405; o agente continua no banco.

## 6. Membros

- A remove B: o agente some da lista de B e as chaves MCP de B passam a receber "não encontrado".
- Convide B de novo; B aceita e depois **Sai do agente**.
- A tenta sair e recebe uma recusa.

## Linha de base (antes da feature, 2026-12-06)

- `dotnet build AvaBot.sln`: 0 erros, 12 avisos.
- `dotnet test AvaBot.Tests`: 579 aprovados, 0 com falha.

## Resultado (depois da feature, 2026-12-06)

- `dotnet build AvaBot.sln`: 0 erros, 12 avisos (os mesmos).
- `dotnet test AvaBot.Tests`: 618 aprovados, 0 com falha.
  - Saíram 11 testes de exclusão/alternância, que deixaram de existir.
  - Entraram 50 testes de membros, convites e suspensão.
- Frontend: `tsc -b` sem erros; `npm run build` ok; `npm run lint` sem problemas novos.
- Pendentes, porque precisam de banco: as seções 2 a 6 deste roteiro e os testes de `AvaBot.Tests.API`.
