using Microsoft.Extensions.Configuration;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Links dos emails a partir de App:PublicUrl (FR-015): producao, homologacao ou localhost. Nunca
/// deduzido do Host da requisicao, que nao existe no worker e pode ser manipulado.
/// </summary>
public class EmailLinkBuilder
{
    public const string DefaultPublicUrl = "https://avabot.net";

    public EmailLinkBuilder(IConfiguration configuration)
    {
        var url = configuration["App:PublicUrl"];
        BaseUrl = (string.IsNullOrWhiteSpace(url) ? DefaultPublicUrl : url.Trim()).TrimEnd('/');
    }

    public string BaseUrl { get; }

    public string Panel() => $"{BaseUrl}/admin";

    /// <summary>O token vai no fragmento: o navegador nao o envia ao servidor, entao nao entra em logs de acesso.</summary>
    public string PasswordReset(string token) => $"{BaseUrl}/redefinir-senha#{token}";

    public string ForgotPassword() => $"{BaseUrl}/esqueci-senha";

    public string Invite(string token) => $"{BaseUrl}/convite/{Uri.EscapeDataString(token)}";

    /// <summary>Pagina de membros do agente selecionado no painel.</summary>
    public string Members() => $"{BaseUrl}/admin/members";

    /// <summary>Configuracoes do agente selecionado no painel (onde se suspende e reativa).</summary>
    public string Settings() => $"{BaseUrl}/admin/settings";

    /// <summary>Pagina de plano do agente selecionado no painel (feature 031).</summary>
    public string Plan() => $"{BaseUrl}/admin/plan";

    /// <summary>Saldo de tokens e protecao do canal publico do agente selecionado (feature 040).</summary>
    public string Tokens() => $"{BaseUrl}/admin/tokens";

    /// <summary>Historico de compras da conta (feature 031).</summary>
    public string Purchases() => $"{BaseUrl}/admin/purchases";
}
