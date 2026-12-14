using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Escolha, configuração e calibração de impressoras e preferências do aplicativo.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class PrintersAndSettingsTests(InterfaceHost host)
{
    [Fact]
    public async Task Elgin_instalada_no_Windows_ja_vem_selecionada_na_primeira_abertura()
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(
            folder,
            async app =>
            {
                await app.NotificationAsync("foi reconhecida e já está selecionada");
                var selection = app.Get<PrinterSelection>();
                Assert.Equal("elgin-l42-pro-full", selection.Current!.ProfileId);
                Assert.Equal(PrinterConnectionKind.WindowsQueue, selection.Current.ConnectionKind);
                Assert.Equal(108, selection.PrintableWidthMm);
                Assert.Contains(selection.Printers, printer => printer.IsSimulation);
            },
            equipment => equipment.Queues.Add(VirtualEquipment.ElginQueue));
    }

    [Fact]
    public async Task Cada_impressora_guarda_a_propria_configuracao()
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(folder, async app =>
        {
            await app.GoToAsync(AppPage.Printers);
            var printers = app.Get<PrintersViewModel>();
            printers.AddCommand.Execute(null);
            var dialog = await app.DialogAsync<AddPrinterDialogViewModel>();
            dialog.ConnectionKind = PrinterConnectionKind.Tcp;
            dialog.AddCommand.Execute(null);
            await app.WaitForAsync(() => dialog.Error.Length > 0, "exigir o endereço");
            dialog.Host = "192.168.0.50";
            dialog.Name = "Estoque";
            dialog.AddCommand.Execute(null);
            await app.DialogsClosedAsync();
            await app.WaitForAsync(() => printers.Selected?.Name == "Estoque", "selecionar a impressora nova");

            printers.Editor!.Darkness = 22;
            printers.Editor.Speed = 2;

            // Troca logo depois de alterar, antes da gravação automática.
            printers.Selected = printers.Items.Single(item => item.IsSimulation);
            await app.IdleAsync();
            printers.Editor!.Darkness = 5;
            await app.IdleAsync();
            printers.Selected = printers.Items.Single(item => item.Name == "Estoque");
            await app.IdleAsync();
            printers.MakeDefaultCommand.Execute(null);
            await app.WaitForAsync(() => app.Get<PrinterSelection>().Current?.Name == "Estoque", "tornar padrão");
        });

        await host.RunAsync(folder, async app =>
        {
            var saved = await app.Get<IPrinterConfigurationService>().GetAllAsync();
            var network = Assert.Single(saved, printer => printer.Name == "Estoque");
            Assert.Equal((22, 2, true), (network.Darkness, network.SpeedIps, network.IsDefault));
            var simulator = Assert.Single(saved, printer => printer.IsSimulation);
            Assert.Equal(5, simulator.Darkness);
            Assert.Equal("Estoque", app.Get<PrinterSelection>().Current!.Name);
        });
    }

    [Fact]
    public Task Assistente_de_calibracao_calcula_grava_e_explica_a_correcao() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Printers);
        var printers = app.Get<PrintersViewModel>();
        printers.CalibratePositionCommand.Execute(null);
        var dialog = await app.DialogAsync<CalibrationDialogViewModel>();
        Assert.False(dialog.ApplyCommand.CanExecute(null));

        // A moldura saiu 1 mm à direita e 0,5 mm acima do lugar.
        dialog.MeasuredLeft += 1;
        dialog.MeasuredTop -= 0.5;
        Assert.Contains("1 mm para a esquerda", dialog.CorrectionText, StringComparison.Ordinal);
        Assert.Contains("0,5 mm para baixo", dialog.CorrectionText, StringComparison.Ordinal);

        dialog.PrintTestCommand.Execute(null);
        var preview = await app.DialogAsync<PrintPreviewDialogViewModel>();
        await app.WaitForAsync(() => preview.Raster is not null, "mostrar a etiqueta de teste");
        preview.PrintCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.Dialogs.Open is [CalibrationDialogViewModel], "voltar ao assistente");

        dialog.ApplyCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Calibração gravada");
        var saved = (await app.Get<IPrinterConfigurationService>().GetAllAsync()).Single(printer => printer.IsDefault);
        Assert.Equal((-1, 0.5), (saved.OffsetXMm, saved.OffsetYMm));
        Assert.Contains("-1 mm", app.Get<SettingsViewModel>().PrinterSummary, StringComparison.Ordinal);
    });

    [Fact]
    public Task Recursos_do_equipamento_no_simulador_nao_fingem_ter_funcionado() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Printers);
        var printers = app.Get<PrintersViewModel>();
        foreach (var command in new[] { printers.FeedCommand, printers.CalibrateSensorCommand, printers.QueryStatusCommand })
        {
            await command.ExecuteAsync(null);
            Assert.True(printers.IsUtilityProblem);
            Assert.Contains("nenhum comando foi enviado", printers.UtilityMessage, StringComparison.Ordinal);
        }

        Assert.Empty(app.Equipment.Sent);
    });

    [Fact]
    public async Task Preferencias_sao_gravadas_na_hora()
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(folder, async app =>
        {
            await app.GoToAsync(AppPage.Settings);
            var settings = app.Get<SettingsViewModel>();
            settings.Theme = AppTheme.Dark;
            settings.Unit = LengthUnit.Centimeter;
            settings.DefaultWidth = 60;
            settings.DefaultHeight = 40;
            settings.StoreName = "Loja Central";
            await app.WaitForAsync(
                () => app.Shell.Unit == LengthUnit.Centimeter && app.Get<ThemeService>().IsDark && settings.StoreName == "Loja Central",
                "aplicar as preferências");

            // O que está na tela acompanha a unidade escolhida.
            await app.GoToAsync(AppPage.Editor);
            app.Editor.Panel = EditorPanel.Label;
            await app.IdleAsync();
            Assert.Contains(" cm", app.Editor.Label.WidthUsageText, StringComparison.Ordinal);
        });
        await host.RunAsync(folder, app =>
        {
            Assert.True(app.Get<ThemeService>().IsDark);
            var label = app.Get<EditorLoader>().CreateNewLabel();
            Assert.Equal(new SizeMm(60, 40), label.LabelSize);
            Assert.Equal("Loja Central", label.Contents[0].StoreName);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Copia_de_seguranca_e_gravada_e_um_arquivo_invalido_e_recusado() => host.RunAsync(async app =>
    {
        await app.GoToAsync(AppPage.Settings);
        var settings = app.Get<SettingsViewModel>();
        app.Equipment.NextPath = Path.Combine(app.Location.DataDirectory, "copia.lsbackup");
        await settings.BackUpCommand.ExecuteAsync(null);
        Assert.True(new FileInfo(app.Equipment.NextPath).Length > 0);

        app.Equipment.NextPath = Path.Combine(app.Location.DataDirectory, "qualquer.lsbackup");
        await File.WriteAllTextAsync(app.Equipment.NextPath, "não é um banco de dados");
        await settings.RestoreCommand.ExecuteAsync(null);
        await app.NotificationAsync("não é uma cópia de segurança válida");
        Assert.Empty(app.Shell.Dialogs.Open);
    });

    [Fact]
    public Task Pesquisa_de_produtos_ignora_acentos_e_preserva_a_lista_ao_limpar() => host.RunAsync(async app =>
    {
        foreach (var product in new[] { SampleProducts.Shirt, SampleProducts.Pants, SampleProducts.Belt })
        {
            await app.Get<IProductService>().SaveAsync(product);
        }

        await app.GoToAsync(AppPage.Products);
        var products = app.Get<ProductsViewModel>();
        products.SearchText = "calca";
        await app.WaitForAsync(() => products.Items.Count == 1, "filtrar");
        products.SearchText = "não existe";
        await app.WaitForAsync(() => products.HasNoMatches, "avisar que nada foi encontrado");
        products.SearchText = string.Empty;
        await app.WaitForAsync(() => products.Items.Count == 3, "mostrar todos");

        products.SetSelection(products.Items.Take(2).ToList());
        products.UseCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is EditorViewModel, "ir para o editor");
        Assert.Equal(2, app.Editor.Content.Labels.Count);
    });
}
