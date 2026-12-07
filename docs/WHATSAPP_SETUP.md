# WhatsApp

**Situação: desligado.** O WPP Connect, que era o provedor do WhatsApp, foi retirado da
infraestrutura do AvaBot. Saíram:

- o serviço `wppconnect` e o `wppconnect.Dockerfile` do `docker compose`;
- o secret `WPP_SECRET_KEY` (pipeline e arquivos `.env*`);
- as chaves `WppConnect__*` do ConfigMap do cluster e dos `appsettings.*.json`;
- a coleção `bruno/WPP Connect`.

Não há outro provedor configurado. A API sobe normalmente, mas as telas de WhatsApp do painel e a
ferramenta MCP `obter_whatsapp` respondem com erro de conexão. Chat web, widget, Telegram, Power BI
e MCP não são afetados.

## O que continua no código

A integração continua na API, à espera de um novo provedor:

- a interface `IWppConnectService` e a implementação `WppConnectService`, atrás da qual um novo
  provedor pode entrar;
- `WhatsappService`, com o webhook `POST /whatsapp/{slug}/webhook`, as sessões e o envio das
  respostas;
- o controle de acesso por número (feature 018), com contatos autorizados, pedidos de acesso e
  frases prontas, e as ferramentas MCP `*_whatsapp`;
- a tela **Agentes › WhatsApp** do painel.

Para religar, é preciso definir um provedor e voltar a configurar a infraestrutura dele (serviço,
URL, chave e webhook). Isso deve ser feito numa feature própria, com spec no Spec Kit.
