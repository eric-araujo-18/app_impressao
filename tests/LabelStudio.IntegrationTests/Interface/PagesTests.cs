using System.Windows.Controls;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>
/// Todas as telas e diálogos abrem, nos dois temas e em tamanhos diferentes, sem nenhum vínculo ou recurso quebrado. A
/// conferência dos avisos do WPF é feita por <see cref="InterfaceHost"/> ao fim de cada teste.
/// </summary>
[Collection(InterfaceGroup.Name)]
public sealed class PagesTests(InterfaceHost host)
{
    [Theory]
    [InlineData(AppTheme.Light, 1360, 860)]
    [InlineData(AppTheme.Dark, 1000, 640)]
    public Task Todas_as_telas_abrem(AppTheme theme, double width, double height) => host.RunAsync(async app =>
    {
        await SeedAsync(app);
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Theme = theme });
        app.Window.Width = width;
        app.Window.Height = height;
        foreach (var page in Enum.GetValues<AppPage>())
        {
            await app.GoToAsync(page);
            Assert.NotNull(app.Shell.CurrentPage);
            Assert.NotEmpty(app.Find<PageHost>());
            AssertAccessible(app);
        }
    });

    [Fact]
    public Task Telas_sem_nenhum_dado_explicam_o_que_fazer() => host.RunAsync(async app =>
    {
        foreach (var template in await app.Get<ITemplateService>().GetAllAsync())
        {
            await app.Get<ITemplateService>().DeleteAsync(template.Id);
        }

        foreach (var printer in await app.Get<IPrinterConfigurationService>().GetAllAsync())
        {
            await app.Get<IPrinterConfigurationService>().DeleteAsync(printer.Id);
        }

        foreach (var page in new[] { AppPage.Products, AppPage.Templates, AppPage.History, AppPage.Printers })
        {
            await app.GoToAsync(page);
            await app.WaitForAsync(() => app.Find<EmptyState>().Any(), $"orientação na tela {page}");
        }

        await app.GoToAsync(AppPage.Home);
        await app.GoToAsync(AppPage.Editor);
        await app.CheckedAsync();
        Assert.Null(app.Editor.Print.Printers.Current);

        // Sem impressora, o botão continua funcionando: explica o que falta.
        app.Editor.Print.PrintCommand.Execute(null);
        await app.NotificationAsync("Adicione uma impressora");
    });

    [Fact]
    public Task Paineis_do_editor_atendem_a_todos_os_tipos_de_elemento() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        var session = app.Get<LabelEditingSession>();
        foreach (var kind in Enum.GetValues<ElementKind>())
        {
            if (session.Document.Elements.All(element => element.Kind != kind))
            {
                session.AddElement(kind);
            }

            session.Select(session.Document.Elements.Last(element => element.Kind == kind).Id);
            foreach (var panel in Enum.GetValues<EditorPanel>())
            {
                app.Editor.Panel = panel;
                await app.IdleAsync();
                AssertAccessible(app);
            }
        }

        session.Select(session.Document.Elements.Select(element => element.Id));
        app.Editor.Panel = EditorPanel.Element;
        await app.IdleAsync();
        session.Select([]);
        await app.IdleAsync();

        // Lista de problemas e avisos, que ficam por cima do desenho.
        app.Editor.Label.Width = 100;
        app.Editor.Label.Count = 3;
        await app.WaitForAsync(() => app.Editor.Print.HasErrors, "apontar problemas");
        app.Editor.Print.IsIssueListOpen = true;
        app.Editor.ClearFieldsCommand.Execute(null);
        await app.IdleAsync();
        AssertAccessible(app);
        app.Editor.Print.IsIssueListOpen = false;
    });

    [Fact]
    public Task Todos_os_dialogos_abrem_e_fecham() => host.RunAsync(async app =>
    {
        app.Equipment.Queues.Add(VirtualEquipment.ElginQueue);
        await SeedAsync(app);

        await app.GoToAsync(AppPage.Editor);
        await OpenAndCancelAsync<ProductPickerDialogViewModel>(app, () => app.Editor.Content.PickProductsCommand.Execute(null));
        await OpenAndCancelAsync<SaveTemplateDialogViewModel>(app, () => app.Editor.SaveTemplateCommand.Execute(null));
        await OpenAndCancelAsync<PrintPreviewDialogViewModel>(app, () => app.Editor.Print.PreviewCommand.Execute(null), async dialog =>
        {
            await app.WaitForAsync(() => dialog.Raster is not null, "desenhar a visualização");
            dialog.IsCommandListOpen = true;
            await app.IdleAsync();
            AssertAccessible(app);
        });
        await OpenAndCancelAsync<ShortcutsDialogViewModel>(app, () => app.Shell.ShowShortcutsCommand.Execute(null));

        await app.GoToAsync(AppPage.Products);
        var products = app.Get<ProductsViewModel>();
        await OpenAndCancelAsync<ProductDialogViewModel>(app, () => products.AddCommand.Execute(null));
        products.SetSelection(new[] { products.Items[0] });
        await OpenAndCancelAsync<MessageDialogViewModel>(app, () => products.DeleteCommand.Execute(null));

        await app.GoToAsync(AppPage.Templates);
        var templates = app.Get<TemplatesViewModel>();
        await OpenAndCancelAsync<PromptDialogViewModel>(app, () => templates.RenameCommand.Execute(templates.Items[0]));

        await app.GoToAsync(AppPage.Printers);
        var printers = app.Get<PrintersViewModel>();
        await OpenAndCancelAsync<PrinterGuideDialogViewModel>(app, () => printers.ShowGuideCommand.Execute(null));
        await OpenAndCancelAsync<CalibrationDialogViewModel>(app, () => printers.CalibratePositionCommand.Execute(null));
        await OpenAndCancelAsync<AddPrinterDialogViewModel>(app, () => printers.AddCommand.Execute(null), async dialog =>
        {
            foreach (var connection in Enum.GetValues<PrinterConnectionKind>())
            {
                dialog.ConnectionKind = connection;
                await app.IdleAsync();
                Assert.NotEmpty(dialog.Models);
                Assert.NotNull(dialog.Model);
                AssertAccessible(app);
            }
        });
    });

    /// <summary>Garante que os testes acima perceberiam um vínculo errado.</summary>
    [Fact]
    public async Task Vinculo_quebrado_faz_o_teste_falhar()
    {
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => host.RunAsync(async app =>
        {
            var text = new TextBlock { DataContext = app.Shell };
            text.SetBinding(TextBlock.TextProperty, "PropriedadeQueNaoExiste");
            await app.IdleAsync();
        }));
        Assert.Contains("PropriedadeQueNaoExiste", failure.Message, StringComparison.Ordinal);
    }

    private static void AssertAccessible(RunningApp app)
    {
        var problems = ScreenReader.FindProblems(app.Window);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static async Task SeedAsync(RunningApp app)
    {
        foreach (var product in new[] { SampleProducts.Shirt, SampleProducts.Pants, SampleProducts.Belt })
        {
            Assert.True((await app.Get<IProductService>().SaveAsync(product)).Succeeded);
        }
    }

    private static async Task OpenAndCancelAsync<T>(RunningApp app, Action open, Func<T, Task>? inspect = null)
        where T : DialogViewModel
    {
        open();
        var dialog = await app.DialogAsync<T>();
        AssertAccessible(app);
        if (inspect is not null)
        {
            await inspect(dialog);
        }

        dialog.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
    }
}
