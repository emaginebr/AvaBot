using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AvaBot.Infra.Repository;

/// <summary>
/// Normalizacao do texto e montagem da consulta da busca textual (feature 021). O mesmo
/// <see cref="Normalize"/> vale para o trecho gravado e para a pergunta, entao acento e caixa nao
/// mudam o resultado.
/// </summary>
public static class KnowledgeSearchText
{
    public const int MaxTerms = 64;

    private static readonly Regex TermPattern = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    /// <summary>Minusculas e sem acentos ("Ação" vira "acao").</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Palavras de pergunta e de ligacao, ja sem acento. O to_tsquery('portuguese') so descarta as
    /// stopwords acentuadas ("são", "é", "você"), e a pergunta chega normalizada ("sao", "e",
    /// "voce"); "quais" nem esta na lista dele. Como o ts_rank nao tem IDF, esses termos puxavam
    /// para o topo trechos cheios de "Quais sao..." (FAQ) e escondiam o trecho do assunto.
    /// </summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "as", "o", "os", "um", "uma", "uns", "umas", "e", "ou", "mas", "nem",
        "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas", "num", "numa",
        "ao", "aos", "para", "pra", "pro", "por", "pelo", "pela", "pelos", "pelas", "com", "sem",
        "sobre", "entre", "ate", "apos", "desde",
        "que", "qual", "quais", "quem", "como", "onde", "quando", "quanto", "quanta", "quantos",
        "quantas", "porque", "porques", "cade",
        "eu", "tu", "ele", "ela", "eles", "elas", "voce", "voces", "me", "te", "se", "lhe", "lhes",
        "meu", "minha", "meus", "minhas", "seu", "sua", "seus", "suas",
        "esse", "essa", "esses", "essas", "este", "esta", "estes", "estas", "isso", "isto",
        "aquele", "aquela", "aquilo", "dele", "dela", "deles", "delas",
        "sao", "ser", "foi", "era", "sera", "estao", "estar", "ha", "tem", "ter", "tinha",
        "pode", "posso", "podem", "vai", "sim", "nao", "ja", "tambem", "so", "mais", "muito",
        "algum", "alguma", "alguns", "algumas", "todo", "toda", "todos", "todas", "outro", "outra",
        "outros", "outras", "demais", "entao", "ai", "la", "aqui"
    };

    /// <summary>
    /// Termos da pergunta unidos por OR ("horario | loja"), no formato do to_tsquery. So letras e
    /// digitos entram, entao nenhum operador de tsquery vindo do usuario passa. Palavras de pergunta
    /// e de ligacao saem (<see cref="StopWords"/>), salvo quando a pergunta so tem elas. Devolve
    /// null quando nao sobra termo.
    /// </summary>
    public static string? BuildOrQuery(string? queryText)
    {
        var allTerms = TermPattern.Matches(Normalize(queryText))
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var contentTerms = allTerms.Where(t => !StopWords.Contains(t)).ToList();
        var terms = (contentTerms.Count > 0 ? contentTerms : allTerms).Take(MaxTerms).ToList();

        return terms.Count == 0 ? null : string.Join(" | ", terms);
    }
}
