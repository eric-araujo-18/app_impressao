using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Converte documentos para JSON e de volta, para o histórico, o rascunho do editor e arquivos de modelo.</summary>
public static class LabelDocumentSerializer
{
    /// <summary>Opções compartilhadas: enums por nome, acentos legíveis e sem propriedades calculadas.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static string Serialize(LabelDocument document) => JsonSerializer.Serialize(document, Options);

    /// <summary>Lê um documento; devolve nulo quando o texto não é um documento válido.</summary>
    public static LabelDocument? TryDeserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var document = JsonSerializer.Deserialize<LabelDocument>(json, Options);
            return document is { Elements: not null, Contents: not null, Composition: not null } ? document : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(RemoveDerivedProperties);
        var options = new JsonSerializerOptions
        {
            WriteIndented = false,
            IgnoreReadOnlyProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            TypeInfoResolver = resolver,
            Converters = { new JsonStringEnumConverter() },
        };
        options.MakeReadOnly();
        return options;
    }

    /// <summary>A posição já é gravada em X, Y, largura e altura; o vínculo com o banco não pertence ao documento.</summary>
    private static void RemoveDerivedProperties(JsonTypeInfo info)
    {
        if (info.Type != typeof(LabelElement))
        {
            return;
        }

        for (var index = info.Properties.Count - 1; index >= 0; index--)
        {
            if (info.Properties[index].Name is nameof(LabelElement.Bounds) or nameof(LabelElement.LabelTemplateId))
            {
                info.Properties.RemoveAt(index);
            }
        }
    }
}
