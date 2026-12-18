using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Tela inicial e relatórios: números, colunas de cada relatório, planilha e impressão com o logotipo.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class ReportPageTests(StoreHost host)
{
    [Fact]
    public Task Inicio_mostra_o_dia_e_relatorios_saem_na_planilha_e_no_papel_com_o_logotipo() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with
        {
            DefaultStoreName = "Loja da Carla",
            Store = settings.Store with { Document = "11222333000181", Phone = "85988887777" },
        });
        Assert.True((await app.Get<IStoreSettingsService>().SetLogoAsync(CreateLogo())).Succeeded);
        var belt = (await app.AddAsync(SampleStore.Belt, stock: 3)).Variations[0];
        await app.AddAsync(new ProductFamily { Name = "Meia", Price = 15, Variations = [new()] });
        await SellAsync(app, belt, 1);

        // A tela inicial é a primeira e mostra o dia, já com a venda.
        await app.GoToAsync(StorePage.Products);
        await app.GoToAsync(StorePage.Home);
        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.Dashboard?.Sales?.Today.Count == 1, "mostrar a venda de hoje");
        Assert.Equal(("Boa tarde, Carla", "Loja da Carla · segunda-feira, 14 de dezembro de 2026"), (home.Greeting, home.DateText));
        Assert.Equal(("R$ 129,00", "1 venda", "R$ 129,00", "R$ 0,00"), (home.TodayText, home.TodayCountText, home.MonthText, home.OutstandingText));
        Assert.Equal(("2 produtos", "1 item", "0 itens"), (home.ProductsText, home.OutOfStockText, home.LowStockText));
        Assert.Equal("1º, Cinto de couro: 1, R$ 129,00", Assert.Single(home.TopSellers).ToString());
        Assert.False(home.ShowLowStockCommand.CanExecute(null));
        app.AssertAccessible();

        // "Sem estoque" leva ao estoque já filtrado.
        home.ShowOutOfStockCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is StockViewModel, "abrir o estoque");
        var stock = (StockViewModel)app.Shell.CurrentPage!;
        await app.WaitForAsync(() => stock.Items.Count == 1, "filtrar os sem estoque");
        Assert.Equal("Meia", stock.Items[0].Product.Name);

        // Relatórios: o primeiro é o de vendas por dia, no mês.
        await app.GoToAsync(StorePage.Reports);
        var reports = Assert.IsType<ReportsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => reports.Table is { Kind: ReportKind.SalesByDay } && !reports.IsBusy, "gerar o relatório");
        Assert.Equal("De 01/12/2026 a 31/12/2026", reports.Table!.Scope);
        Assert.Equal(["14/12/2026", "Total"], reports.Lines.Select(line => line.Cells[0]));
        Assert.True(reports.Lines[^1].IsTotal);
        Assert.StartsWith("Totais. Dia: Total, Vendas: 1,", reports.Lines[^1].ToString(), StringComparison.Ordinal);
        Assert.Equal(reports.Table.Columns.Select(column => column.Header), Headers(app));
        app.AssertAccessible();

        // A posição de estoque não tem período, e as colunas mudam com o relatório.
        reports.Selected = ReportsViewModel.AllReports.Single(option => option.Kind == ReportKind.StockPosition);
        await app.WaitForAsync(() => reports.Table is { Kind: ReportKind.StockPosition } && !reports.IsBusy, "gerar a posição de estoque");
        Assert.False(reports.UsesPeriod);

        // A loja não usa categorias, como vem de fábrica: nem o filtro nem a coluna aparecem.
        Assert.False(reports.UsesCategory);
        Assert.Equal(["Código", "Produto", "Tamanho", "Cor", "Saldo", "Custo", "Valor a custo", "Preço", "Valor a venda"], Headers(app));
        Assert.Equal(["Cinto de couro", "Meia", string.Empty], reports.Lines.Select(line => line.Cells[1]));
        app.AssertAccessible();

        // Impressão: o logotipo e os dados da loja no cabeçalho; nada vai para uma impressora de verdade.
        reports.PrintCommand.Execute(null);
        await app.NotificationAsync("Relatório \"Posição de estoque\" enviado para a impressora.");
        var (document, description) = Assert.Single(app.Desk.Printed);
        Assert.Equal("Posição de estoque", description);
        var text = new TextRange(document.ContentStart, document.ContentEnd).Text;
        foreach (var expected in new[] { "Loja da Carla", "CNPJ 11.222.333/0001-81", "Posição de estoque", "Posição em 14/12/2026", "por Carla", "Cinto de couro", "R$ 129,00" })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }

        Assert.NotNull(Assert.Single(Images(document)).Source);
        app.Desk.ConfirmsPrinting = false;
        reports.PrintCommand.Execute(null);
        await app.IdleAsync();
        Assert.Single(app.Desk.Printed);

        // Planilha com as mesmas linhas e os totais.
        var target = Path.Combine(app.Location.DataDirectory, "posicao");
        app.Desk.NextPath = target;
        reports.ExportCommand.Execute(null);
        await app.NotificationAsync("Relatório \"Posição de estoque\" gravado em planilha.");
        var lines = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(target + ".csv")).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Código;Produto;Tamanho;Cor;Saldo;Custo;Valor a custo;Preço;Valor a venda", lines[0]);
        Assert.EndsWith(";Cinto de couro;;;2;61,00;122,00;129,00;258,00", lines[1], StringComparison.Ordinal);
        Assert.Equal("Total;;;;2;;122,00;;258,00", lines[^1]);
    });

    [Fact]
    public Task Funcionario_sem_relatorios_nao_ve_valores_e_exportar_pede_autorizacao() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var belt = (await app.AddAsync(SampleStore.Belt, stock: 3)).Variations[0];
        await SellAsync(app, belt, 1);
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);

        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.Dashboard is not null, "mostrar o início");
        Assert.Equal(("Boa tarde, Davi", false, false, true), (home.Greeting, home.ShowsSales, home.CanSeeReports, home.CanSell));
        Assert.Equal("1 produto", home.ProductsText);
        Assert.DoesNotContain(app.Shell.Items, item => item.Page is StorePage.Reports && item.IsVisible);
        app.AssertAccessible();

        await app.Get<ISettingsService>().UpdateAsync(settings => settings with
        {
            Store = settings.Store with { EmployeePermissions = [.. AccessRules.EmployeeDefaults, AccessRight.ViewReports] },
        });
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        await app.WaitForAsync(() => home.Dashboard?.Sales is not null, "mostrar as vendas");
        Assert.Equal("R$ 129,00", home.TodayText);

        await app.GoToAsync(StorePage.Reports);
        var reports = Assert.IsType<ReportsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => reports.Table is not null && !reports.IsBusy, "gerar o relatório");
        Assert.DoesNotContain(reports.Table!.Columns, column => column.Header.Contains("Margem", StringComparison.Ordinal));

        // Levar para a planilha é exportar dados: pede a permissão das planilhas.
        app.Desk.NextPath = null;
        reports.ExportCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.Contains("exportar relatórios", authorization.Message, StringComparison.Ordinal);
        authorization.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
    });

    private static async Task SellAsync(RunningStore app, Product product, decimal quantity)
    {
        var total = Money.Round(product.Price!.Value * quantity);
        var result = await app.Get<ISaleService>().RegisterAsync(new SaleDraft
        {
            Items = [new(product.Id, quantity, Discount.None)],
            ExpectedTotal = total,
            Payments = [new SalePayment { Method = PaymentMethod.Cash, Amount = total, ReceivedAmount = total }],
        });
        Assert.True(result.Succeeded, result.ErrorMessage);
        await app.IdleAsync();
    }

    private static List<string> Headers(RunningStore app) =>
        [.. app.Find<DataGrid>().Single(grid => grid.Name == "Table").Columns.Select(column => (string)column.Header)];

    private static IEnumerable<Image> Images(FlowDocument document) => Descendants(document).OfType<Image>();

    private static IEnumerable<object> Descendants(object parent)
    {
        if (parent is not DependencyObject node)
        {
            yield break;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>Imagem PNG pequena, como um logotipo.</summary>
    private static byte[] CreateLogo()
    {
        const int width = 8;
        const int height = 4;
        var pixels = Enumerable.Repeat((byte)0x80, width * height * 3).ToArray();
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
