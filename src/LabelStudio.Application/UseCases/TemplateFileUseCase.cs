using System.Text.Json;
using System.Text.Json.Nodes;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.UseCases;

/// <summary>Exporta e importa modelos em arquivos, para cópia entre computadores.</summary>
public sealed class TemplateFileUseCase(ITemplateService templates)
{
    public const string FileExtension = ".lsmodelo";

    private const string FormatName = "LabelStudio.Modelo";
    private const int FormatVersion = 1;
    private const long MaxFileSize = 5 * 1024 * 1024;

    private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true, Encoder = LabelDocumentSerializer.Options.Encoder };

    /// <summary>Grava o modelo em um arquivo de texto JSON.</summary>
    public static Task ExportAsync(LabelTemplate template, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);

        // Dados de produtos não fazem parte do modelo: exporta-se apenas o nome da loja padrão.
        var document = template.ToDocument();
        var root = new JsonObject
        {
            ["Format"] = FormatName,
            ["Version"] = FormatVersion,
            ["Description"] = template.Description,
            ["PreferredSpeedIps"] = template.PreferredSpeedIps,
            ["PreferredDarkness"] = template.PreferredDarkness,
            ["Document"] = JsonSerializer.SerializeToNode(document, LabelDocumentSerializer.Options),
        };
        return File.WriteAllTextAsync(path, root.ToJsonString(IndentedOptions), cancellationToken);
    }

    /// <summary>Lê o arquivo e grava um novo modelo, renomeando-o se o nome já existir.</summary>
    public async Task<OperationResult<LabelTemplate>> ImportAsync(string path, CancellationToken cancellationToken = default)
    {
        if (new FileInfo(path) is { Exists: true, Length: > MaxFileSize })
        {
            return InvalidFile();
        }

        var template = Parse(await File.ReadAllTextAsync(path, cancellationToken));
        if (template is null)
        {
            return InvalidFile();
        }

        if (string.IsNullOrWhiteSpace(template.Name))
        {
            template.Name = Path.GetFileNameWithoutExtension(path);
        }

        template.Name = await templates.GetAvailableNameAsync(template.Name, cancellationToken);
        return await templates.SaveAsync(template, cancellationToken);
    }

    private static LabelTemplate? Parse(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject root
                || root["Format"]?.GetValue<string>() != FormatName
                || root["Version"]?.GetValue<int>() > FormatVersion)
            {
                return null;
            }

            var document = LabelDocumentSerializer.TryDeserialize(root["Document"]?.ToJsonString());
            if (document is null)
            {
                return null;
            }

            var template = new LabelTemplate
            {
                Name = document.Name ?? string.Empty,
                Description = root["Description"]?.GetValue<string>() ?? string.Empty,
                PreferredSpeedIps = root["PreferredSpeedIps"]?.GetValue<int>(),
                PreferredDarkness = root["PreferredDarkness"]?.GetValue<int>(),
            };
            template.ApplyDocument(document);

            // Identificadores novos evitam conflito quando o mesmo arquivo é importado mais de uma vez.
            template.Elements = [.. template.Elements.Select(element => element.CloneAsNew())];
            return template;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static OperationResult<LabelTemplate> InvalidFile() =>
        Operation.Failure<LabelTemplate>("template.file.invalid", "Este arquivo não é um modelo do LabelStudio ou está danificado.");
}
