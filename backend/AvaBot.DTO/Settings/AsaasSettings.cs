namespace AvaBot.DTO.Settings;

/// <summary>Ambiente do Asaas (feature 032, skill dotnet-asaas). Contas e chaves sao separadas por ambiente.</summary>
public enum AsaasEnvironment
{
    Sandbox = 0,
    Production = 1
}

/// <summary>
/// Configuracao do Asaas (feature 032, research R1/R2). Opcional: sem ApiKey o pagamento fica desligado, a API
/// sobe normalmente e as rotas de pagamento respondem 503. Com a chave, Validate() roda na subida.
/// </summary>
public class AsaasSettings
{
    public const string SectionName = "Asaas";
    public const string SANDBOX_API_URL = "https://api-sandbox.asaas.com/v3/";
    public const string PRODUCTION_API_URL = "https://api.asaas.com/v3/";
    public const string SANDBOX_KEY_PREFIX = "$aact_hmlg_";
    public const string PRODUCTION_KEY_PREFIX = "$aact_prod_";

    /// <summary>Sandbox (padrao) ou Production. Define a URL quando ApiUrl esta vazio.</summary>
    public AsaasEnvironment Environment { get; set; } = AsaasEnvironment.Sandbox;

    /// <summary>Chave de API do ambiente escolhido. So em secrets/env, nunca no Git. Vazia: pagamento desligado.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Opcional: sobrescreve a URL do ambiente. Vazio = URL padrao do ambiente.</summary>
    public string? ApiUrl { get; set; }

    /// <summary>Token que o Asaas envia no header asaas-access-token de cada aviso (webhook).</summary>
    public string WebhookToken { get; set; } = string.Empty;

    /// <summary>Header User-Agent (obrigatorio no Asaas).</summary>
    public string UserAgent { get; set; } = "AvaBot";

    public int TimeoutSeconds { get; set; } = 30;

    public bool IsProduction => Environment == AsaasEnvironment.Production;

    /// <summary>Pagamento ligado: ha chave de API.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public string ResolveApiUrl()
    {
        var url = string.IsNullOrWhiteSpace(ApiUrl)
            ? (IsProduction ? PRODUCTION_API_URL : SANDBOX_API_URL)
            : ApiUrl.Trim();
        return url.EndsWith('/') ? url : url + "/";
    }

    /// <summary>
    /// Erros de configuracao. So faz sentido com a chave presente (IsConfigured). As mensagens nomeiam o item,
    /// nunca o valor da chave ou do token.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        var key = ApiKey?.Trim() ?? string.Empty;
        if (key.Length == 0)
            errors.Add("Asaas:ApiKey é obrigatório (use a variável Asaas__ApiKey).");
        else if (IsProduction && !key.StartsWith(PRODUCTION_KEY_PREFIX, StringComparison.Ordinal))
            errors.Add("Asaas:ApiKey não é uma chave de Produção e Asaas:Environment = Production.");
        else if (!IsProduction && !key.StartsWith(SANDBOX_KEY_PREFIX, StringComparison.Ordinal))
            errors.Add("Asaas:ApiKey não é uma chave de Sandbox e Asaas:Environment = Sandbox.");

        if (string.IsNullOrWhiteSpace(WebhookToken))
            errors.Add("Asaas:WebhookToken é obrigatório quando o pagamento está ligado (use a variável Asaas__WebhookToken).");
        if (!Uri.TryCreate(ResolveApiUrl(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            errors.Add("Asaas:ApiUrl deve ser um endereço HTTPS.");
        if (TimeoutSeconds <= 0)
            errors.Add("Asaas:TimeoutSeconds deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(UserAgent))
            errors.Add("Asaas:UserAgent é obrigatório.");
        return errors;
    }
}
