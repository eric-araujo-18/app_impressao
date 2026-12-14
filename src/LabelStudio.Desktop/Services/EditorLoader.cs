using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Services;

/// <summary>Abre etiquetas no editor a partir de qualquer tela, sem descartar alterações sem aviso.</summary>
public sealed class EditorLoader(
    LabelEditingSession session,
    ITemplateService templates,
    ISettingsService settings,
    DialogService dialogs,
    NavigationService navigation,
    NotificationService notifications)
{
    /// <summary>Começa uma etiqueta com o tamanho e as preferências padrão.</summary>
    public async Task<bool> NewLabelAsync()
    {
        if (!await ConfirmDiscardAsync())
        {
            return false;
        }

        Replace(CreateNewLabel());
        return true;
    }

    /// <summary>Abre um modelo salvo. Os dados de produtos já preenchidos são mantidos e passam a usar o novo desenho.</summary>
    public async Task<bool> OpenTemplateAsync(int templateId)
    {
        if (!await ConfirmDiscardAsync())
        {
            return false;
        }

        if (await templates.FindAsync(templateId) is not { } template)
        {
            notifications.ShowError("Este modelo não existe mais.");
            return false;
        }

        var current = session.PrintableDocument.Contents;
        var hasData = current.Any(content => !content.IsProductEmpty);
        var storeName = template.DefaultStoreName.Length > 0 ? template.DefaultStoreName : settings.Current.DefaultStoreName;
        IReadOnlyList<LabelContent> contents = hasData
            ? [.. current.Select(content => content with { StoreName = storeName })]
            : [LabelContent.Empty with { StoreName = storeName }];
        var document = template.ToDocument(contents);
        if (contents.Count > 1)
        {
            document = document with { Composition = document.Composition with { ContentMode = Domain.Enums.ContentMode.Individual } };
        }

        session.Load(document, template.Id, new PrintPreferences(template.PreferredSpeedIps, template.PreferredDarkness));
        navigation.GoTo(AppPage.Editor);
        return true;
    }

    /// <summary>Reabre uma etiqueta impressa anteriormente, com os mesmos dados.</summary>
    public async Task<bool> OpenDocumentAsync(LabelDocument document)
    {
        if (!await ConfirmDiscardAsync())
        {
            return false;
        }

        Replace(document);
        return true;
    }

    public LabelDocument CreateNewLabel()
    {
        var preferences = settings.Current;
        return StarterLabel.Create(
            preferences.DefaultLabelSize,
            preferences.DefaultMarginMm,
            preferences.DefaultSpacingMm,
            preferences.DefaultStoreName,
            preferences.DefaultFontFamily);
    }

    /// <summary>
    /// Troca o desenho e os dados digitados. Os dados não fazem parte de um modelo salvo, portanto em vez de perdê-los o
    /// aviso oferece voltar à etiqueta anterior.
    /// </summary>
    private void Replace(LabelDocument next)
    {
        var (document, templateId, preferences, isSaved) =
            (session.Document, session.TemplateId, session.Preferences, !session.HasUnsavedChanges);
        var hasData = session.PrintableDocument.Contents.Any(content => !content.IsProductEmpty);
        session.Load(next);
        navigation.GoTo(AppPage.Editor);
        if (hasData)
        {
            notifications.ShowInfo("A etiqueta que estava em edição foi substituída.", "Voltar a ela", () =>
            {
                session.Load(document, templateId, preferences, isSaved);
                navigation.GoTo(AppPage.Editor);
            });
        }
    }

    private async Task<bool> ConfirmDiscardAsync() =>
        !session.HasUnsavedChanges || await dialogs.ConfirmAsync(
            "Descartar as alterações?",
            "A etiqueta em edição tem mudanças que não foram salvas em um modelo. Para mantê-las, cancele e use Salvar modelo.",
            "Descartar alterações",
            isDestructive: true);
}
