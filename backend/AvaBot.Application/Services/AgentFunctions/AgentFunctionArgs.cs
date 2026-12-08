using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Leitura tipada dos argumentos (JSON) de uma funcao do agente. Nome do parametro sem diferenciar
/// maiusculas; null vale como ausente. Erros viram ArgumentException com a mensagem em portugues.
/// </summary>
public sealed class AgentFunctionArgs
{
    /// <summary>Opcoes de leitura dos objetos e listas (camelCase, enums como texto), como o SDK do MCP fazia.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly JsonElement _root;

    public AgentFunctionArgs(JsonElement root)
    {
        _root = root;
    }

    public static string RequiredMessage(string name) => $"O parametro '{name}' e obrigatorio";

    public static string InvalidMessage(string name, string expected) => $"O parametro '{name}' deve ser {expected}";

    public bool TryGet(string name, out JsonElement value)
    {
        value = default;
        if (_root.ValueKind != JsonValueKind.Object) return false;

        foreach (var property in _root.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (property.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return false;
            value = property.Value;
            return true;
        }

        return false;
    }

    public string RequiredString(string name) =>
        OptionalString(name) ?? throw new ArgumentException(RequiredMessage(name));

    public string? OptionalString(string name)
    {
        if (!TryGet(name, out var value)) return null;

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
            _ => throw new ArgumentException(InvalidMessage(name, "um texto"))
        };
    }

    public long RequiredLong(string name) =>
        OptionalLong(name) ?? throw new ArgumentException(RequiredMessage(name));

    public long? OptionalLong(string name)
    {
        if (!TryGet(name, out var value)) return null;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            return number;
        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;

        throw new ArgumentException(InvalidMessage(name, "um numero inteiro"));
    }

    public int RequiredInt(string name) =>
        OptionalInt(name) ?? throw new ArgumentException(RequiredMessage(name));

    public int? OptionalInt(string name)
    {
        var value = OptionalLong(name);
        if (value == null) return null;
        if (value < int.MinValue || value > int.MaxValue)
            throw new ArgumentException(InvalidMessage(name, "um numero inteiro"));
        return (int)value.Value;
    }

    public int Int(string name, int defaultValue) => OptionalInt(name) ?? defaultValue;

    public bool RequiredBool(string name) =>
        OptionalBool(name) ?? throw new ArgumentException(RequiredMessage(name));

    public bool? OptionalBool(string name)
    {
        if (!TryGet(name, out var value)) return null;

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
            _ => throw new ArgumentException(InvalidMessage(name, "true ou false"))
        };
    }

    public string[]? OptionalStringArray(string name)
    {
        if (!TryGet(name, out var value)) return null;
        if (value.ValueKind != JsonValueKind.Array)
            throw new ArgumentException(InvalidMessage(name, "uma lista de textos"));

        return value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString() ?? string.Empty
                : throw new ArgumentException(InvalidMessage(name, "uma lista de textos")))
            .ToArray();
    }

    /// <summary>Objeto ou lista desserializado com <see cref="JsonOptions"/>.</summary>
    public T? Optional<T>(string name) where T : class
    {
        if (!TryGet(name, out var value)) return null;

        try
        {
            return value.Deserialize<T>(JsonOptions);
        }
        catch (JsonException)
        {
            throw new ArgumentException(InvalidMessage(name, "no formato descrito na funcao"));
        }
    }

    public T Required<T>(string name) where T : class =>
        Optional<T>(name) ?? throw new ArgumentException(RequiredMessage(name));
}
