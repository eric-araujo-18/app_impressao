using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Modelos salvos e a etiqueta em edição, que sobrevive ao fechamento do aplicativo.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class TemplatesAndDraftTests(InterfaceHost host)
{
    [Fact]
    public async Task Modelo_salvo_e_reaberto_com_o_mesmo_desenho()
    {
        using var folder = new TemporaryFolder();
        LabelDocument? saved = null;
        await host.RunAsync(folder, async app =>
        {
            await app.GoToAsync(AppPage.Editor);
            app.Editor.Label.Width = 40;
            app.Editor.Label.Height = 25;
            app.Editor.Label.Count = 2;
            app.Editor.Label.Speed = 3;
            var session = app.Get<LabelEditingSession>();
            session.Select(session.Document.Elements.First(element => element.Kind == ElementKind.Price).Id);
            app.Editor.Element.IsBold = true;
            Assert.True(app.Editor.HasUnsavedChanges);

            app.Editor.SaveTemplateCommand.Execute(null);
            var dialog = await app.DialogAsync<SaveTemplateDialogViewModel>();
            Assert.True(dialog.IsNew);
            dialog.Name = "Vitrine 40 x 25";
            dialog.SaveCommand.Execute(null);
            await app.DialogsClosedAsync();
            await app.NotificationAsync("Vitrine 40 x 25");
            Assert.False(app.Editor.HasUnsavedChanges);
            saved = session.Document;
        });

        await host.RunAsync(folder, async app =>
        {
            await app.GoToAsync(AppPage.Templates);
            var templates = app.Get<TemplatesViewModel>();
            templates.SearchText = "vitrine";
            templates.OpenCommand.Execute(Assert.Single(templates.Items));
            await app.WaitForAsync(() => app.Shell.CurrentPage is EditorViewModel, "abrir o modelo no editor");
            var session = app.Get<LabelEditingSession>();
            Assert.Equal(saved!.LabelSize, session.Document.LabelSize);
            Assert.Equal(2, session.Document.Composition.Count);
            Assert.Equal(3, session.Preferences.SpeedIps);
            Assert.Equal(saved.Elements.Select(Describe), session.Document.Elements.Select(Describe));
        });

        static string Describe(Domain.Entities.LabelElement element) =>
            $"{element.Kind} {element.XMm:0.###} {element.YMm:0.###} {element.WidthMm:0.###} {element.HeightMm:0.###} {element.FontSizePt:0.##} {element.IsBold}";
    }

    [Fact]
    public Task Salvar_de_novo_atualiza_o_modelo_de_origem() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        var template = app.Editor.Templates[0];
        var count = app.Editor.Templates.Count;
        app.Editor.SelectedTemplate = template;
        await app.WaitForAsync(() => app.Editor.SelectedTemplate?.Id == template.Id, "abrir o modelo");
        app.Editor.Label.MarginLeft = 4;
        app.Editor.SaveTemplateCommand.Execute(null);
        var dialog = await app.DialogAsync<SaveTemplateDialogViewModel>();
        Assert.True(dialog.IsUpdate);
        dialog.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal(count, (await app.Get<ITemplateService>().GetAllAsync()).Count);
        Assert.Equal(4, (await app.Get<ITemplateService>().FindAsync(template.Id))!.MarginLeftMm);
    });

    [Fact]
    public Task Trocar_de_modelo_com_alteracoes_pergunta_antes_e_mantem_os_dados() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Assert.Single(app.Editor.Content.Fields, field => field.Kind == ElementKind.ProductName).Value = "Camiseta";
        app.Editor.Label.MarginLeft = 4;
        var template = app.Editor.Templates[0];

        app.Editor.SelectedTemplate = template;
        await app.AnswerAsync(confirm: false);
        Assert.Null(app.Editor.SelectedTemplate);

        app.Editor.SelectedTemplate = template;
        await app.AnswerAsync(confirm: true);
        await app.WaitForAsync(() => app.Editor.SelectedTemplate?.Id == template.Id, "abrir o modelo");
        Assert.Equal("Camiseta", app.Get<LabelEditingSession>().ActiveContent.ProductName);

        // Sem mudanças no desenho não há o que perder: os dados vão junto para o outro modelo.
        app.Editor.SelectedTemplate = app.Editor.Templates[1];
        await app.WaitForAsync(() => app.Editor.SelectedTemplate?.Id == app.Editor.Templates[1].Id, "abrir o segundo modelo");
        Assert.Equal("Camiseta", app.Get<LabelEditingSession>().ActiveContent.ProductName);
    });

    [Fact]
    public Task Modelos_podem_ser_duplicados_renomeados_exportados_importados_e_excluidos() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Templates);
        var templates = app.Get<TemplatesViewModel>();
        var count = templates.Items.Count;
        var original = templates.Items[0].Name;

        templates.DuplicateCommand.Execute(templates.Items[0]);
        await app.WaitForAsync(() => templates.Items.Count == count + 1, "duplicar");
        var copy = templates.Items.Single(card => card.Name != original && card.Name.StartsWith(original, StringComparison.Ordinal));

        templates.RenameCommand.Execute(copy);
        var rename = await app.DialogAsync<PromptDialogViewModel>();
        rename.Text = original;
        await rename.ConfirmCommand.ExecuteAsync(null);
        Assert.NotEmpty(rename.Error);
        rename.Text = "Liquidação";
        await rename.ConfirmCommand.ExecuteAsync(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => templates.Items.Any(card => card.Name == "Liquidação"), "renomear");

        app.Equipment.NextPath = Path.Combine(app.Location.DataDirectory, "liquidacao.lsmodelo");
        await templates.ExportCommand.ExecuteAsync(templates.Items.Single(card => card.Name == "Liquidação"));
        Assert.True(File.Exists(app.Equipment.NextPath));

        templates.DeleteCommand.Execute(templates.Items.Single(card => card.Name == "Liquidação"));
        await app.AnswerAsync(confirm: true);
        await app.WaitForAsync(() => templates.Items.All(card => card.Name != "Liquidação"), "excluir");

        await templates.ImportCommand.ExecuteAsync(null);
        await app.WaitForAsync(() => templates.Items.Any(card => card.Name == "Liquidação"), "importar");

        // Um arquivo qualquer não derruba o aplicativo nem entra na lista.
        await File.WriteAllTextAsync(app.Equipment.NextPath, "isto não é um modelo");
        await templates.ImportCommand.ExecuteAsync(null);
        Assert.Equal(count + 1, templates.Items.Count);
    });

    [Fact]
    public async Task Etiqueta_em_edicao_volta_na_proxima_abertura()
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(folder, async app =>
        {
            Assert.False(app.Get<DraftKeeper>().WasRestored);
            await app.GoToAsync(AppPage.Editor);
            Assert.Single(app.Editor.Content.Fields, field => field.Kind == ElementKind.ProductName).Value = "Ainda não terminei";
            app.Editor.Label.Width = 63;
        });
        await host.RunAsync(folder, async app =>
        {
            Assert.True(app.Get<DraftKeeper>().WasRestored);
            await app.GoToAsync(AppPage.Editor);
            var session = app.Get<LabelEditingSession>();
            Assert.Equal("Ainda não terminei", session.ActiveContent.ProductName);
            Assert.Equal(63, session.Document.LabelSize.Width);
            Assert.True(app.Editor.HasUnsavedChanges);
            app.Get<SettingsViewModel>().RestoreDraft = false;
            app.Editor.Label.Width = 64;
        });
        await host.RunAsync(folder, app =>
        {
            Assert.False(app.Get<DraftKeeper>().WasRestored);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Limpar_campos_pode_ser_desfeito() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Assert.Single(app.Editor.Content.Fields, field => field.Kind == ElementKind.ProductName).Value = "Camiseta";
        app.Editor.ClearFieldsCommand.Execute(null);
        Assert.True(app.Get<LabelEditingSession>().ActiveContent.IsProductEmpty);
        app.Get<NotificationService>().Items[^1].ActCommand.Execute(null);
        Assert.Equal("Camiseta", app.Get<LabelEditingSession>().ActiveContent.ProductName);
        await app.IdleAsync();
    });
}
