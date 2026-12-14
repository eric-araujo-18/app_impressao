using LabelStudio.Application.Editing;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Storage;

/// <summary>Etiqueta em edição, guardada para não perder o trabalho ao fechar o aplicativo ou em uma queda de energia.</summary>
public interface IDraftStore
{
    /// <summary>Último rascunho gravado, ou nulo quando não há um ou ele não pode ser lido.</summary>
    Task<LabelDraft?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(LabelDraft draft, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}

/// <param name="Document">Documento em edição.</param>
/// <param name="TemplateId">Modelo salvo do qual ele partiu, quando houver.</param>
/// <param name="Preferences">Ajustes de impressão escolhidos para a etiqueta.</param>
/// <param name="HasUnsavedChanges">Indica que o desenho tem alterações que o modelo de origem não tem.</param>
public sealed record LabelDraft(
    LabelDocument Document,
    int? TemplateId = null,
    PrintPreferences? Preferences = null,
    bool HasUnsavedChanges = true);
