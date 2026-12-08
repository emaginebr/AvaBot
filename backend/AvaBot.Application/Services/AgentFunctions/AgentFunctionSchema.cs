using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Monta o JSON Schema (type object) dos parametros de uma funcao do agente. Tipos simples sao escritos a
/// mao; listas de objetos usam o JsonSchemaExporter com as descricoes dos DTOs.
/// </summary>
public static class AgentFunctionSchema
{
    public const string Empty = "{\"type\":\"object\",\"properties\":{}}";

    private static readonly JsonSerializerOptions ExportOptions = new(AgentFunctionArgs.JsonOptions)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    public static string Object(params AgentFunctionParameter[] parameters)
    {
        var properties = new JsonObject();
        var required = new JsonArray();

        foreach (var parameter in parameters)
        {
            properties[parameter.Name] = parameter.Schema.DeepClone();
            if (parameter.Required)
                required.Add(parameter.Name);
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties
        };
        if (required.Count > 0)
            schema["required"] = required;

        return schema.ToJsonString();
    }

    public static AgentFunctionParameter String(string name, string description, bool required = false) =>
        new(name, Simple("string", description), required);

    public static AgentFunctionParameter Long(string name, string description, bool required = true) =>
        new(name, Simple("integer", description), required);

    public static AgentFunctionParameter Int(string name, string description, int? defaultValue = null, bool required = false)
    {
        var schema = Simple("integer", description);
        if (defaultValue.HasValue)
            schema["default"] = defaultValue.Value;
        return new(name, schema, required);
    }

    public static AgentFunctionParameter Bool(string name, string description, bool required = false) =>
        new(name, Simple("boolean", description), required);

    public static AgentFunctionParameter StringArray(string name, string description, bool required = false) =>
        new(name, new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = new JsonObject { ["type"] = "string" }
        }, required);

    /// <summary>Parametro de tipo complexo (lista de DTOs), com o schema exportado do tipo.</summary>
    public static AgentFunctionParameter Of<T>(string name, string description, bool required = false)
    {
        var node = JsonSchemaExporter.GetJsonSchemaAsNode(ExportOptions, typeof(T), new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, schema) =>
            {
                var attributes = context.PropertyInfo?.AttributeProvider?.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true);
                if (attributes?.FirstOrDefault() is DescriptionAttribute description && schema is JsonObject obj)
                    obj["description"] = description.Description;
                return schema;
            }
        });

        if (node is JsonObject obj)
            obj["description"] = description;

        return new(name, node, required);
    }

    private static JsonObject Simple(string type, string description) => new()
    {
        ["type"] = type,
        ["description"] = description
    };
}

public sealed record AgentFunctionParameter(string Name, JsonNode Schema, bool Required);
