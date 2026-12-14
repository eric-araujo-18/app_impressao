using System.Text;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Do cadastro do produto ao histórico, passando pelas mesmas telas e comandos que o usuário usa.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class PrintingFlowTests(InterfaceHost host)
{
    [Fact]
    public Task Produtos_diferentes_em_uma_composicao_de_tres_chegam_ao_historico_como_simulacao() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Products);
        foreach (var product in new[] { SampleProducts.Shirt, SampleProducts.Pants, SampleProducts.Belt })
        {
            app.Get<ProductsViewModel>().AddCommand.Execute(null);
            var form = await app.DialogAsync<ProductDialogViewModel>();
            form.Name = product.Name;
            form.Code = product.Code;
            form.Price = ElementPrice(product.Price);
            form.Size = product.Size;
            form.Color = product.Color;
            form.Barcode = product.Barcode;
            form.SaveCommand.Execute(null);
            await app.DialogsClosedAsync();
        }

        await app.WaitForAsync(() => app.Get<ProductsViewModel>().Items.Count == 3, "listar os produtos");

        await app.GoToAsync(AppPage.Editor);
        var template = app.Editor.Templates.First(candidate => candidate.LabelsPerComposition == 3);
        app.Editor.SelectedTemplate = template;
        await app.WaitForAsync(() => app.Editor.SelectedTemplate?.Id == template.Id, "abrir o modelo");

        app.Editor.Content.PickProductsCommand.Execute(null);
        var picker = await app.DialogAsync<ProductPickerDialogViewModel>();
        await app.WaitForAsync(() => picker.Items.Count == 3, "listar os produtos para escolha");
        picker.SelectAllCommand.Execute(null);
        Assert.Equal("Usar 3 etiquetas", picker.ConfirmText);
        picker.ConfirmCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.CheckedAsync();

        var document = app.Get<LabelEditingSession>().PrintableDocument;
        Assert.Equal(ContentMode.Individual, document.Composition.ContentMode);
        Assert.Equal(["CAL-010", "CAM-001", "CIN-003"], document.Contents.Select(content => content.ProductCode).Order());
        Assert.Equal("3 etiquetas", app.Editor.Print.TotalText);
        Assert.False(app.Editor.Print.HasErrors, string.Join(" | ", app.Editor.Print.Issues.Select(issue => issue.Message)));

        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Raster is not null, "desenhar a visualização");
        Assert.Equal("Simular 3 etiquetas", preview.PrintText);
        Assert.Equal(1, preview.PageCount);
        Assert.Equal(3, preview.Plan!.Scene.Pages[0].Labels.Count);
        preview.PrintCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("nada foi enviado a uma impressora");

        await app.GoToAsync(AppPage.History);
        var entry = Assert.Single(app.Get<HistoryViewModel>().Items);
        Assert.Equal("Simulação", entry.OutcomeText);
        Assert.Equal(3, entry.TotalLabels);
        Assert.Equal(template.Name, entry.TemplateName);
        Assert.Contains("Camiseta básica", entry.ProductList, StringComparison.Ordinal);
        Assert.Contains("Cinto de couro", entry.ProductList, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(entry.Entry.JobReference, "etiqueta-001.png")));
        Assert.Empty(app.Equipment.Sent);
    });

    [Fact]
    public Task Uma_etiqueta_digitada_a_mao_e_impressa_com_varias_copias() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Type(app, ElementKind.ProductName, "Vestido floral");
        Type(app, ElementKind.Price, "229");
        app.Editor.Print.Copies = 4;
        await app.CheckedAsync();
        Assert.Equal("4 etiquetas", app.Editor.Print.TotalText);

        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");

        // A quantidade muda e o botão é usado antes de a visualização acompanhar.
        preview.Copies = 6;
        preview.PrintCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.GoToAsync(AppPage.History);
        var entry = Assert.Single(app.Get<HistoryViewModel>().Items);
        Assert.Equal(6, entry.TotalLabels);
        Assert.Contains("Vestido floral", entry.ProductList, StringComparison.Ordinal);
    });

    [Fact]
    public Task Impressora_real_recebe_os_comandos_e_o_resultado_nao_afirma_que_imprimiu() => WithElginAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Type(app, ElementKind.ProductName, "Camiseta");
        Type(app, ElementKind.Barcode, "7891234567895");
        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");
        Assert.Equal("Imprimir 1 etiqueta", preview.PrintText);
        preview.PrintCommand.Execute(null);
        await app.DialogsClosedAsync();

        var commands = Encoding.Latin1.GetString(Assert.Single(app.Equipment.Sent));
        Assert.StartsWith("^XA", commands, StringComparison.Ordinal);
        Assert.Contains("^BE", commands, StringComparison.Ordinal);
        await app.GoToAsync(AppPage.History);
        var entry = Assert.Single(app.Get<HistoryViewModel>().Items);
        Assert.Equal("Na fila do Windows", entry.OutcomeText);
        Assert.DoesNotContain(app.Notifications, message => message.Contains("impressa", StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public Task Falha_no_envio_e_explicada_sem_fechar_a_visualizacao_e_permite_repetir() => WithElginAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Type(app, ElementKind.ProductName, "Camiseta");
        app.Equipment.Failure = "A impressora está desligada ou desconectada.";
        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");
        preview.PrintCommand.Execute(null);
        await app.WaitForAsync(() => preview.Failure.Length > 0, "explicar a falha");
        Assert.Equal(app.Equipment.Failure, preview.Failure);
        Assert.Contains(preview, app.Shell.Dialogs.Open);

        app.Equipment.Failure = string.Empty;
        preview.PrintCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Single(app.Equipment.Sent);
        await app.GoToAsync(AppPage.History);
        Assert.Equal(["Falhou", "Na fila do Windows"], app.Get<HistoryViewModel>().Items.Select(item => item.OutcomeText).Order());
    });

    [Fact]
    public Task Composicao_larga_demais_para_a_impressora_nao_pode_ser_impressa() => WithElginAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        app.Editor.Label.Width = 50;
        app.Editor.Label.Count = 3;
        app.Editor.Label.Arrangement = LabelArrangement.SideBySide;
        await app.WaitForAsync(() => app.Editor.Print.HasErrors, "apontar o problema");
        Assert.True(app.Editor.Label.IsTooWide);
        Assert.Contains(app.Editor.Print.Issues, issue => issue.Message.Contains("108", StringComparison.Ordinal));

        app.Editor.Print.PrintCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");
        Assert.False(preview.PrintCommand.CanExecute(null));
        preview.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Empty(app.Equipment.Sent);

        // Uma abaixo da outra, as mesmas três cabem.
        app.Editor.Label.Arrangement = LabelArrangement.Stacked;
        await app.WaitForAsync(() => !app.Editor.Print.HasErrors, "aceitar a nova disposição");
    });

    [Fact]
    public Task Exportacao_grava_imagem_pdf_e_comandos() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Type(app, ElementKind.ProductName, "Camiseta");
        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");

        var target = Path.Combine(app.Location.DataDirectory, "etiqueta");
        app.Equipment.NextPath = target;
        await preview.ExportPngCommand.ExecuteAsync(null);
        await preview.ExportPdfCommand.ExecuteAsync(null);
        await preview.ExportCommandsCommand.ExecuteAsync(null);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], (await File.ReadAllBytesAsync(target + ".png")).Take(4));
        Assert.StartsWith("%PDF", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(target + ".pdf")), StringComparison.Ordinal);
        Assert.StartsWith("^XA", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(target + ".prn")), StringComparison.Ordinal);

        preview.IsCommandListOpen = true;
        await app.WaitForAsync(() => preview.Commands.Contains("^XA", StringComparison.Ordinal), "mostrar os comandos");
        preview.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
    });

    [Fact]
    public Task Historico_permite_repetir_o_envio_e_reabrir_a_etiqueta() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Editor);
        Type(app, ElementKind.ProductName, "Jaqueta");
        await PrintAsync(app);
        Type(app, ElementKind.ProductName, "Outro produto");

        await app.GoToAsync(AppPage.History);
        var history = app.Get<HistoryViewModel>();
        history.SetSelection(new[] { history.Items[0] });
        history.PrintAgainCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");
        Assert.Equal("Jaqueta", preview.Plan!.Document.Contents[0].ProductName);
        preview.PrintCommand.Execute(null);
        await app.WaitForAsync(() => history.Items.Count == 2, "gravar a repetição");

        history.SetSelection(new[] { history.Items[1] });
        history.OpenInEditorCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is EditorViewModel, "voltar ao editor");
        Assert.Equal("Jaqueta", app.Get<LabelEditingSession>().ActiveContent.ProductName);

        // O que estava sendo digitado não se perde.
        await app.NotificationAsync("foi substituída");
        app.Get<NotificationService>().Items[^1].ActCommand.Execute(null);
        Assert.Equal("Outro produto", app.Get<LabelEditingSession>().ActiveContent.ProductName);
    });

    private static string ElementPrice(decimal? price) => price?.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) ?? string.Empty;

    private static void Type(RunningApp app, ElementKind kind, string value) =>
        Assert.Single(app.Editor.Content.Fields, field => field.Kind == kind).Value = value;

    private static async Task PrintAsync(RunningApp app)
    {
        app.Editor.Print.PreviewCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Plan is not null, "planejar");
        preview.PrintCommand.Execute(null);
        await app.DialogsClosedAsync();
    }

    /// <summary>Abre o aplicativo em um computador que já tem a impressora da Elgin instalada.</summary>
    private async Task WithElginAsync(Func<RunningApp, Task> test)
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(
            folder,
            async app =>
            {
                Assert.Equal(VirtualEquipment.ElginQueue.QueueName, app.Editor.Print.Printers.Current?.QueueName);
                await test(app);
            },
            equipment => equipment.Queues.Add(VirtualEquipment.ElginQueue));
    }
}
