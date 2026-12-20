using System.Text;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>
/// Aceitação: o caminho completo de uma loja, pelas telas, do primeiro acesso à restauração de uma cópia. O LabelStudio recebe o pedido de
/// etiquetas e imprime no simulador, escolhido de propósito: nada chega a uma impressora de verdade.
/// </summary>
[Collection(InterfaceGroup.Name)]
public sealed class AcceptanceTests(StoreHost host)
{
    /// <summary>CPF de exemplo com dígitos verificadores corretos.</summary>
    private const string AnaCpf = "529.982.247-25";

    [Fact]
    public async Task Loja_completa_do_primeiro_acesso_a_restauracao_da_copia()
    {
        using var folder = new TemporaryFolder();
        var backup = string.Empty;
        await host.RunAsync(folder, async app =>
        {
            await SetUpStoreAsync(app);
            await PrintLabelsInLabelStudioAsync(app);
            await RegisterCustomerAsync(app);

            app.Shell.SignOutCommand.Execute(null);
            await app.SignInAsync("davi", RunningStore.EmployeePassword);
            await SellAsEmployeeAsync(app);
            await ReturnAndCancelAsync(app);
            await CheckHistoryAsync(app);

            app.Shell.SignOutCommand.Execute(null);
            await app.SignInAsync("carla", RunningStore.AdminPassword);
            await CheckHomeAndReportsAsync(app);
            await ExportAndImportAsync(app);
            backup = await CopyAndScheduleRestoreAsync(app);
        });

        // O teste continua no mesmo processo: as conexões guardadas para reúso seriam do aplicativo já fechado.
        SqliteConnection.ClearAllPools();

        await host.RunAsync(folder, async app =>
        {
            await app.SignInAsync("carla", RunningStore.AdminPassword);
            await CheckRestoredDataAsync(app);
            Assert.True(File.Exists(backup));
            Assert.Single(Directory.GetFiles(app.Location.BackupsDirectory, "* antes da restauração.lsbackup"));
        });
    }

    /// <summary>Administradora, funcionário e dois produtos, um deles com grade. A loja não usa categorias, como vem de fábrica.</summary>
    private static async Task SetUpStoreAsync(RunningStore app)
    {
        await app.CreateAdministratorAsync();
        Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);

        app.Shell.ManageUsersCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is UsersViewModel { Items.Count: 1 }, "abrir os usuários");
        var users = (UsersViewModel)app.Shell.CurrentPage!;
        users.AddCommand.Execute(null);
        var user = await app.DialogAsync<UserDialogViewModel>();
        (user.Name, user.Login, user.Password, user.Confirmation) = ("Davi", "davi", RunningStore.EmployeePassword, RunningStore.EmployeePassword);
        Assert.Equal(UserRole.Employee, user.Role.Value);
        user.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => users.Items.Count == 2, "mostrar o funcionário");

        // Camiseta com grade de dois tamanhos e duas cores, cinco peças de cada.
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        products.AddCommand.Execute(null);
        var shirt = await app.DialogAsync<ProductEditorViewModel>();
        app.AssertAccessible();
        (shirt.Name, shirt.Cost, shirt.Price, shirt.MinimumStock) = ("Camiseta básica", 24.50m, 59.90m, 2);
        shirt.HasVariations = true;
        (shirt.SizesText, shirt.ColorsText) = ("P, M", "Preta, Branca");
        shirt.GenerateVariationsCommand.Execute(null);
        Assert.Equal("4 variações incluídas.", shirt.GridMessage);
        foreach (var row in shirt.Variations)
        {
            row.OpeningStock = 5;
        }

        Assert.StartsWith("R$ 35,40", shirt.ProfitText, StringComparison.Ordinal);
        shirt.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();

        products.AddCommand.Execute(null);
        var belt = await app.DialogAsync<ProductEditorViewModel>();
        (belt.Name, belt.Cost, belt.Price) = ("Cinto de couro", 61m, 129m);
        belt.OnlyVariation.OpeningStock = 3;
        belt.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => products.Items.Count == 2, "listar os produtos");

        var saved = await FamiliesAsync(app);
        Assert.Equal([("Camiseta básica", string.Empty, 4, 20m), ("Cinto de couro", string.Empty, 1, 3m)], saved.Select(family =>
            (family.Name, family.Category?.Name ?? string.Empty, family.Variations.Count, family.Variations.Sum(variation => variation.Stock))));
    }

    /// <summary>A lista de etiquetas sai do StockManager e o LabelStudio, aberto sobre os mesmos dados, imprime no simulador.</summary>
    private static async Task PrintLabelsInLabelStudioAsync(RunningStore app)
    {
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        products.SetSelection(products.Items.Where(row => row.Name == "Camiseta básica").ToList());
        products.PrintLabelsCommand.Execute(null);
        var labels = await app.PageAsync<LabelsViewModel>();
        Assert.Equal(4, labels.Rows.Count);
        labels.MatchStockCommand.Execute(null);
        Assert.Equal("4 produtos · 20 etiquetas", labels.TotalText);
        labels.SetOneEachCommand.Execute(null);
        Assert.Equal("4 produtos · 4 etiquetas", labels.TotalText);
        app.AssertAccessible();
        labels.SendCommand.Execute(null);
        await app.NotificationAsync("4 etiquetas enviadas ao LabelStudio");
        Assert.Empty(labels.Rows);
        Assert.Equal(1, app.Desk.Calls);

        using var labelStudio = new AppFixture(app.Location.DataDirectory, SingleInstance.LabelStudio, app.Clock);
        await labelStudio.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        var contents = await labelStudio.Get<ILabelRequestService>().TakeAsync(AppFixture.Token);
        Assert.Equal(4, contents.Count);
        Assert.All(contents, content => Assert.Equal((true, 59.90m), (content.ProductName.StartsWith("Camiseta básica", StringComparison.Ordinal), content.Price)));
        Assert.Empty(await labelStudio.Get<ILabelRequestService>().TakeAsync(AppFixture.Token));

        var template = (await labelStudio.Get<ITemplateService>().GetAllAsync(AppFixture.Token)).Single(item => item.Name == "Etiqueta de preço");
        var simulator = (await labelStudio.Get<IPrinterConfigurationService>().GetAllAsync(AppFixture.Token)).Single(printer => printer.IsSimulation);
        Assert.Equal(PrinterConnectionKind.Simulation, simulator.ConnectionKind);
        var printing = labelStudio.Get<IPrinterService>();
        var plan = printing.CreatePlan(template.ToDocument(contents), simulator, PrintOptions.Default);
        var result = await printing.PrintAsync(plan, AppFixture.Token);
        Assert.Equal(PrintOutcome.Simulated, result.Outcome);
        Assert.StartsWith(labelStudio.Location.SimulationDirectory, result.Reference, StringComparison.Ordinal);
        Assert.Equal(plan.Scene.Pages.Count, Directory.GetFiles(result.Reference, "etiqueta-*.png").Length);
    }

    private static async Task RegisterCustomerAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Customers);
        var customers = Assert.IsType<CustomersViewModel>(app.Shell.CurrentPage);
        customers.AddCommand.Execute(null);
        var form = await app.DialogAsync<CustomerDialogViewModel>();
        (form.Name, form.Document, form.WhatsApp) = ("Ana Souza", AnaCpf, "11912345678");
        form.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => customers.Items.Count == 1, "listar a cliente");
    }

    /// <summary>Davi vende para a cliente com desconto acima do limite, autorizado por Carla, e depois uma venda avulsa pelo início.</summary>
    private static async Task SellAsEmployeeAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Home);
        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.Dashboard is not null, "mostrar o início");
        Assert.Equal((false, false, "2 produtos", "1 cliente"), (home.ShowsSales, home.CanSeeReports, home.ProductsText, home.CustomersText));

        await app.GoToAsync(StorePage.Customers);
        var customers = Assert.IsType<CustomersViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => customers.Items.Count == 1, "listar a cliente");
        customers.SetSelection(customers.Items.ToList());
        customers.SellCommand.Execute(null);
        var checkout = await app.PageAsync<CheckoutViewModel>();
        Assert.Equal("Ana Souza", checkout.CustomerText);
        checkout.Finder.Query = "camiseta preta";
        Assert.False(await checkout.AddTypedAsync());
        checkout.AddMatchCommand.Execute(checkout.Finder.Matches.Single(match => match.Name.Contains("· P ·", StringComparison.Ordinal)));
        checkout.Items[0].Quantity = 2;
        checkout.Finder.Query = await BeltCodeAsync(app);
        Assert.True(await checkout.AddTypedAsync());
        Assert.Equal(248.80m, checkout.Total);
        app.AssertAccessible();

        // 15% sobre a venda passa do limite de 10% de quem não pode autorizar descontos.
        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        finish.DiscountType = FinishSaleDialogViewModel.DiscountTypes[1];
        finish.DiscountValue = 15;
        Assert.Equal(211.48m, finish.Total);
        Assert.Contains("será pedida a autorização", finish.DiscountWarning, StringComparison.Ordinal);

        // Parte no PIX, o resto em dinheiro: o aplicativo só registra como foi pago.
        Assert.Equal(PaymentMethod.Pix, finish.Payment!.Method.Value);
        finish.Payment.Amount = 100;
        finish.AddPaymentCommand.Execute(null);
        var cash = finish.Payments[1];
        Assert.Equal((PaymentMethod.Cash, 111.48m), (cash.Method.Value, cash.Amount));
        cash.Received = 111.48m;
        Assert.Empty(finish.BalanceText);
        app.AssertAccessible();
        finish.SaveCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.StartsWith("Davi não tem permissão para conceder desconto acima do limite.", authorization.Message, StringComparison.Ordinal);
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
        var done = await app.DialogAsync<SaleDoneDialogViewModel>();
        Assert.Equal(("Venda 000001 concluída", "PIX + Dinheiro"), (done.Title, done.PaymentText));
        done.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal((3m, 2m), (await StockAsync(app, "Camiseta básica", "P", "Preta"), await StockAsync(app, "Cinto de couro")));

        await app.GoToAsync(StorePage.Home);
        home.NewSaleCommand.Execute(null);
        checkout = await app.PageAsync<CheckoutViewModel>();
        Assert.Equal(Sale.UnidentifiedCustomer, checkout.CustomerText);
        checkout.Finder.Query = await BeltCodeAsync(app);
        Assert.True(await checkout.AddTypedAsync());
        checkout.FinishCommand.Execute(null);
        finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        Assert.Equal(129m, finish.Payment!.Amount);
        finish.SaveCommand.Execute(null);
        done = await app.DialogAsync<SaleDoneDialogViewModel>();
        Assert.Equal("Venda 000002 concluída", done.Title);
        done.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal(1m, await StockAsync(app, "Cinto de couro"));
    }

    /// <summary>Devolução de uma camiseta e cancelamento da venda avulsa, os dois com a senha de Carla.</summary>
    private static async Task ReturnAndCancelAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Sales);
        var sales = Assert.IsType<SalesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => sales.Items.Count == 2, "listar as vendas");

        sales.SetSelection(sales.Items.Where(row => row.Number == "000001").ToList());
        sales.ReturnItemsCommand.Execute(null);
        await AuthorizeAsync(app);
        var giveBack = await app.DialogAsync<ReturnDialogViewModel>();
        Assert.Equal(["Camiseta básica · P · Preta", "Cinto de couro"], giveBack.Lines.Select(line => line.Description));
        giveBack.Lines[0].Quantity = 1;
        giveBack.Reason = ReturnDialogViewModel.Reasons[0];
        giveBack.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Devolução registrada.");
        Assert.Equal(4m, await StockAsync(app, "Camiseta básica", "P", "Preta"));

        sales.SetSelection(sales.Items.Where(row => row.Number == "000002").ToList());
        sales.CancelSaleCommand.Execute(null);
        await AuthorizeAsync(app);
        var cancel = await app.DialogAsync<CancelSaleDialogViewModel>();
        cancel.Reason = "Cliente desistiu da compra";
        cancel.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal(2m, await StockAsync(app, "Cinto de couro"));
        await app.WaitForAsync(
            () => sales.Items.Single(row => row.Number == "000001").Status == "Devolvida parcialmente" && sales.Items.Single(row => row.Number == "000002").Status == "Cancelada",
            "atualizar a lista");
    }

    /// <summary>O histórico do cinto mostra cada passo, com o saldo depois de cada um; nada é apagado.</summary>
    private static async Task CheckHistoryAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 2, "listar os produtos");
        products.SetSelection(products.Items.Where(row => row.Name == "Cinto de couro").ToList());
        products.ShowMovementsCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is MovementsViewModel { Items.Count: 4 }, "mostrar o histórico do cinto");
        var movements = (MovementsViewModel)app.Shell.CurrentPage!;
        Assert.Equal(
            [
                ("Estoque inicial", 3m, 3m, "Carla"),
                ("Venda", -1m, 2m, "Davi, autorizado por Carla"),
                ("Venda", -1m, 1m, "Davi"),
                ("Cancelamento de venda", 1m, 2m, "Davi, autorizado por Carla"),
            ],
            movements.Items.OrderBy(row => row.Movement.Id).Select(row => (row.Kind, row.Movement.Quantity, row.Movement.Balance, row.User)));
        app.AssertAccessible();
    }

    /// <summary>Carla vê os valores do dia no início e confere os relatórios.</summary>
    private static async Task CheckHomeAndReportsAsync(RunningStore app)
    {
        var sold = (await app.Get<ISaleService>().SearchAsync(new SaleFilter(), new PageRequest(0, 10))).Items.Single(sale => sale.Number == 1);
        Assert.True(sold.NetTotal is > 0 and < 211.48m);

        await app.GoToAsync(StorePage.Home);
        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.Dashboard?.Sales is not null, "mostrar as vendas no início");
        Assert.Equal(("1 venda", BrazilianFormat.Money(sold.NetTotal), "0 itens"), (home.TodayCountText, home.TodayText, home.OutOfStockText));

        // Uma peça de cada: o cinto vem antes, por ter rendido mais. A camiseta devolvida não conta.
        Assert.Equal(2, home.TopSellers.Count);
        Assert.Equal("1º, Cinto de couro: 1, R$ 109,65", home.TopSellers[0].ToString());
        Assert.StartsWith("2º, Camiseta básica · P · Preta: 1, R$ ", home.TopSellers[1].ToString(), StringComparison.Ordinal);

        home.OpenReportsCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is ReportsViewModel { Table.Kind: ReportKind.SalesByDay, IsBusy: false }, "gerar o relatório");
        var reports = (ReportsViewModel)app.Shell.CurrentPage!;
        Assert.Equal(["14/12/2026", "Total"], reports.Lines.Select(line => line.Cells[0]));

        reports.Selected = ReportsViewModel.AllReports.Single(option => option.Kind == ReportKind.StockPosition);
        await app.WaitForAsync(() => reports.Table is { Kind: ReportKind.StockPosition } && !reports.IsBusy, "gerar a posição de estoque");
        Assert.Equal(6, reports.Lines.Count);
        Assert.Equal(("Total", "21"), (reports.Lines[^1].Cells[0], reports.Lines[^1].Cells[4]));

        reports.Selected = ReportsViewModel.AllReports.Single(option => option.Kind == ReportKind.Movements);
        await app.WaitForAsync(() => reports.Table is { Kind: ReportKind.Movements } && !reports.IsBusy, "gerar as movimentações");
        Assert.Contains(reports.Lines, line => line.Cells.Contains("Devolução"));
        Assert.Contains(reports.Lines, line => line.Cells.Contains("Cancelamento de venda"));
        app.AssertAccessible();
    }

    /// <summary>Planilhas: os produtos exportados voltam sem mudar nada, e a importação de clientes mostra o que muda antes de gravar.</summary>
    private static async Task ExportAndImportAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Exchange);
        var page = Assert.IsType<ExchangeViewModel>(app.Shell.CurrentPage);
        var folder = Path.Combine(app.Location.DataDirectory, "Planilhas");
        Directory.CreateDirectory(folder);

        app.Desk.NextPath = Path.Combine(folder, "produtos");
        page.ExportCommand.Execute(ExchangeViewModel.RegisterExports.Single(option => option.Kind == ExportKind.Products));
        await app.NotificationAsync("Planilha de produtos gravada, com 5 linhas.");
        app.Desk.NextPath = Path.Combine(folder, "produtos.xlsx");
        page.ImportCommand.Execute(ExchangeViewModel.ImportOptions.Single(option => option.Kind == ImportKind.Products));
        var products = await app.DialogAsync<ImportDialogViewModel>();
        products.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => products.IsPreviewing, "mostrar a prévia dos produtos");
        Assert.Equal(("5 linhas: 5 sem mudança", "Não há nada para incluir nem atualizar."), (products.SummaryText, products.Guidance));
        Assert.False(products.ImportCommand.CanExecute(null));
        products.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();

        app.Desk.NextPath = Path.Combine(folder, "vendas");
        page.ExportCommand.Execute(ExchangeViewModel.PeriodExports.Single(option => option.Kind == ExportKind.Sales));
        await app.NotificationAsync("Planilha de vendas gravada");
        var sales = string.Join('\n', ExportedSheet.Lines(await File.ReadAllBytesAsync(Path.Combine(folder, "vendas.xlsx"))));
        Assert.Contains("000001", sales, StringComparison.Ordinal);
        Assert.Contains("Ana Souza", sales, StringComparison.Ordinal);

        var file = Path.Combine(folder, "clientes.csv");
        await File.WriteAllTextAsync(file, $"Nome;CPF/CNPJ;E-mail\nAna Souza;{AnaCpf};ana@example.com\nBruno Lima;;\n", Encoding.UTF8);
        app.Desk.NextPath = file;
        page.ImportCommand.Execute(ExchangeViewModel.ImportOptions.Single(option => option.Kind == ImportKind.Customers));
        var customers = await app.DialogAsync<ImportDialogViewModel>();
        customers.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => customers.IsPreviewing, "mostrar a prévia dos clientes");
        Assert.Equal("2 linhas: 1 nova · 1 atualizada", customers.SummaryText);
        app.AssertAccessible();
        customers.ImportCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Importação concluída: 1 linha incluída e 1 linha atualizada.");
    }

    /// <summary>Faz a cópia, muda algo depois dela e agenda a restauração, como o botão faria antes de reiniciar.</summary>
    /// <returns>O arquivo da cópia.</returns>
    private static async Task<string> CopyAndScheduleRestoreAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Backups);
        var page = Assert.IsType<BackupsViewModel>(app.Shell.CurrentPage);
        var file = Path.Combine(app.Location.DataDirectory, "Pendrive", "Loja.lsbackup");
        app.Desk.NextPath = file;
        page.CreateCommand.Execute(null);
        await app.NotificationAsync("Cópia gravada e conferida.");

        await app.AddAsync(new ProductFamily { Name = "Boné", Price = 40m, Variations = [new()] }, stock: 5);

        // O botão pede confirmação e reinicia o aplicativo, o que fecharia o teste: a resposta aqui é não, e a restauração é agendada direto.
        page.RestoreCommand.Execute(null);
        await app.AnswerAsync(false);
        Assert.True((await app.Get<IBackupService>().ScheduleRestoreAsync(file)).Succeeded);
        return file;
    }

    /// <summary>Depois de reabrir, tudo é como na cópia: o produto cadastrado depois dela some, e nada do resto se perde.</summary>
    private static async Task CheckRestoredDataAsync(RunningStore app)
    {
        var families = await FamiliesAsync(app);
        Assert.Equal([("Camiseta básica", 19m), ("Cinto de couro", 2m)], families.Select(family => (family.Name, family.Variations.Sum(variation => variation.Stock))));

        var users = await app.Get<IUserService>().GetAllAsync();
        Assert.Equal(["Carla", "Davi"], users.Select(user => user.Name).Order());

        var customers = (await app.Get<ICustomerService>().SearchAsync(null, PageRequest.All)).Items;
        Assert.Equal(["Ana Souza", "Bruno Lima"], customers.Select(customer => customer.Name).Order());
        var ana = customers.Single(customer => customer.Name == "Ana Souza");
        Assert.Equal(("ana@example.com", "11912345678"), (ana.Email, ana.WhatsApp));

        await app.GoToAsync(StorePage.Sales);
        var sales = Assert.IsType<SalesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => sales.Items.Count == 2, "listar as vendas");
        Assert.Equal(
            [("000001", "Ana Souza", "Devolvida parcialmente", "Davi, autorizado por Carla"), ("000002", Sale.UnidentifiedCustomer, "Cancelada", "Davi")],
            sales.Items.OrderBy(row => row.Number).Select(row => (row.Number, row.Customer, row.Status, row.User)));
        app.AssertAccessible();
    }

    private static async Task AuthorizeAsync(RunningStore app)
    {
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
    }

    private static async Task<IReadOnlyList<ProductFamily>> FamiliesAsync(RunningStore app) =>
        [.. (await app.Get<ICatalogService>().SearchAsync(new CatalogFilter(), PageRequest.All)).Items.OrderBy(family => family.Name)];

    private static async Task<string> BeltCodeAsync(RunningStore app) =>
        (await FamiliesAsync(app)).Single(family => family.Name == "Cinto de couro").Variations[0].Code;

    private static async Task<decimal> StockAsync(RunningStore app, string name, string size = "", string color = "") =>
        (await FamiliesAsync(app)).Single(family => family.Name == name).Variations.Single(variation => variation.Size == size && variation.Color == color).Stock;
}
