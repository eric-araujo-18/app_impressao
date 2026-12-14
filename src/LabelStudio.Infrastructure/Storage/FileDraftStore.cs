using System.Text.Json;
using System.Text.Json.Nodes;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Infrastructure.Storage;

/// <summary>
/// Guarda o rascunho em um arquivo separado do banco. A troca do arquivo é feita só depois da gravação completa, então uma
/// queda de energia preserva ao menos o rascunho anterior.
/// </summary>
public sealed class FileDraftStore(IDataLocation location, ILogger<FileDraftStore> logger) : IDraftStore, IDisposable
{
    internal const string FileName = "rascunho.json";

    private const string TemplateProperty = "TemplateId";
    private const string DocumentProperty = "Document";
    private const string SpeedProperty = "PreferredSpeedIps";
    private const string DarknessProperty = "PreferredDarkness";
    private const string UnsavedProperty = "HasUnsavedChanges";

    private readonly SemaphoreSlim _gate = new(1, 1);

    private string FilePath => Path.Combine(location.DataDirectory, FileName);

    public async Task<LabelDraft?> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(FilePath) || JsonNode.Parse(await File.ReadAllTextAsync(FilePath, cancellationToken)) is not JsonObject root)
            {
                return null;
            }

            var document = LabelDocumentSerializer.TryDeserialize(root[DocumentProperty]?.ToJsonString());
            return document is null
                ? null
                : new LabelDraft(
                    document,
                    root[TemplateProperty]?.GetValue<int>(),
                    new PrintPreferences(root[SpeedProperty]?.GetValue<int>(), root[DarknessProperty]?.GetValue<int>()),
                    root[UnsavedProperty]?.GetValue<bool>() ?? true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(exception, "O rascunho não pôde ser lido e foi ignorado.");
            return null;
        }
    }

    public async Task SaveAsync(LabelDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var root = new JsonObject
        {
            [TemplateProperty] = draft.TemplateId,
            [SpeedProperty] = draft.Preferences?.SpeedIps,
            [DarknessProperty] = draft.Preferences?.Darkness,
            [UnsavedProperty] = draft.HasUnsavedChanges,
            [DocumentProperty] = JsonSerializer.SerializeToNode(draft.Document, LabelDocumentSerializer.Options),
        };
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var partial = FilePath + ".tmp";
            await File.WriteAllTextAsync(partial, root.ToJsonString(), cancellationToken);
            File.Move(partial, FilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Perder o rascunho não pode interromper a edição.
            logger.LogWarning(exception, "O rascunho não pôde ser gravado.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "O rascunho não pôde ser apagado.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
