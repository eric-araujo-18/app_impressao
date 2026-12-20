using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>
/// Imagens de todas as telas e janelas, para conferir o alinhamento a olho. Só roda com a variável de ambiente CAPTURAS apontando para a
/// pasta onde as imagens serão gravadas; sem ela, não faz nada.
/// </summary>
[Collection(InterfaceGroup.Name)]
public sealed class ScreenshotTests(StoreHost host)
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("CAPTURAS");

    [Fact]
    public async Task Grava_imagens_das_telas_e_janelas()
    {
        if (string.IsNullOrEmpty(Folder))
        {
            return;
        }

        Directory.CreateDirectory(Folder);
        foreach (var (width, height) in new[] { (1360, 860), (1000, 640) })
        {
            await host.RunAsync(app => CaptureAllAsync(app, width, height));
        }
    }

    private static async Task CaptureAllAsync(RunningStore app, int width, int height)
    {
        app.Window.Width = width;
        app.Window.Height = height;
        var suffix = $"{width}x{height}";
        await app.CreateAdministratorAsync();
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { UsesCategories = true } });
        await app.AddAsync(SampleStore.Shirt, stock: 5);
        await app.AddAsync(SampleStore.Belt, stock: 2);
        var customer = await app.Get<ICustomerService>().SaveAsync(new Customer { Name = "Ana Souza de Araújo", Phone = "88994486974", City = "Crato", State = "CE" });
        Assert.True(customer.Succeeded, customer.ErrorMessage);

        foreach (var page in Enum.GetValues<StorePage>())
        {
            await app.GoToAsync(page);
            await Task.Delay(300);
            await app.IdleAsync();
            Save(app, $"{suffix}-pagina-{page}");
        }

        await DialogsAsync(app, suffix, customer.Value!);
        await FinanceAsync(app, suffix);
    }

    private static async Task DialogsAsync(RunningStore app, string suffix, Customer customer)
    {
        // Venda com dois itens para a cliente e a finalização em carnê.
        app.Get<SalesCoordinator>().NewSale(customer);
        var checkout = await app.PageAsync<CheckoutViewModel>();
        checkout.Finder.Query = "cinto";
        await checkout.AddTypedAsync();
        checkout.Finder.Query = "camiseta preta";
        await checkout.AddTypedAsync();
        if (checkout.Finder.Matches.Count > 0)
        {
            checkout.AddMatchCommand.Execute(checkout.Finder.Matches[0]);
        }

        await app.IdleAsync();
        Save(app, $"{suffix}-caixa-com-itens");
        checkout.ChooseCustomerCommand.Execute(null);
        await CaptureDialogAsync<CustomerPickerDialogViewModel>(app, $"{suffix}-dialogo-escolher-cliente");
        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        await Task.Delay(200);
        Save(app, $"{suffix}-dialogo-finalizar");
        finish.AddPaymentCommand.Execute(null);
        await app.IdleAsync();
        Save(app, $"{suffix}-dialogo-finalizar-dividido");
        finish.RemovePaymentCommand.Execute(finish.Payments[1]);
        finish.Payment!.Method = finish.Methods.First(method => method.Value == PaymentMethod.Carne);
        await app.IdleAsync();
        Save(app, $"{suffix}-dialogo-finalizar-carne");
        finish.SaveCommand.Execute(null);
        await CaptureDialogAsync<SaleDoneDialogViewModel>(app, $"{suffix}-dialogo-venda-concluida");

        var coordinator = app.Get<SalesCoordinator>();
        var sale = checkout.LastSale!;
        _ = coordinator.OpenSaleAsync(sale.Id);
        await CaptureDialogAsync<SaleDetailDialogViewModel>(app, $"{suffix}-dialogo-detalhe-venda");
        _ = coordinator.ReturnAsync(sale.Id);
        await CaptureDialogAsync<ReturnDialogViewModel>(app, $"{suffix}-dialogo-devolucao");
        _ = coordinator.CancelAsync(sale.Id);
        await CaptureDialogAsync<CancelSaleDialogViewModel>(app, $"{suffix}-dialogo-cancelar");
        _ = coordinator.ReceiveAsync(sale.Id, sale.Payments[0].Id);
        await CaptureDialogAsync<ReceiveDialogViewModel>(app, $"{suffix}-dialogo-receber");

        // Clientes.
        await app.GoToAsync(StorePage.Customers);
        var customers = Assert.IsType<CustomersViewModel>(app.Shell.CurrentPage);
        customers.AddCommand.Execute(null);
        await CaptureDialogAsync<CustomerDialogViewModel>(app, $"{suffix}-dialogo-cliente");
        await app.WaitForAsync(() => customers.Items.Count > 0, "listar os clientes");
        customers.SetSelection(customers.Items.Take(1).ToList());
        customers.OpenCommand.Execute(null);
        await CaptureDialogAsync<CustomerFileDialogViewModel>(app, $"{suffix}-dialogo-ficha-cliente");

        // Produtos.
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        products.AddCommand.Execute(null);
        await CaptureDialogAsync<ProductEditorViewModel>(app, $"{suffix}-dialogo-produto");
        var catalog = app.Get<CatalogCoordinator>();
        var variations = (await app.Get<ICatalogService>().SearchVariationsAsync(new(), new(0, 10))).Items;
        _ = catalog.MoveStockAsync(StockAction.Entry, variations);
        await CaptureDialogAsync<StockEntryDialogViewModel>(app, $"{suffix}-dialogo-entrada-estoque");

        // Categorias e usuários.
        await app.GoToAsync(StorePage.Categories);
        var categories = Assert.IsType<CategoriesViewModel>(app.Shell.CurrentPage);
        categories.AddCommand.Execute(null);
        await CaptureDialogAsync<CategoryDialogViewModel>(app, $"{suffix}-dialogo-categoria");
        await app.GoToAsync(StorePage.Users);
        var users = Assert.IsType<UsersViewModel>(app.Shell.CurrentPage);
        users.AddCommand.Execute(null);
        await CaptureDialogAsync<UserDialogViewModel>(app, $"{suffix}-dialogo-usuario");
    }

    /// <summary>Contas a receber com o carnê já vendido, o caixa aberto com lançamentos e a tela inicial com os dois.</summary>
    private static async Task FinanceAsync(RunningStore app, string suffix)
    {
        var receivables = app.Get<IReceivableService>();
        var today = DateOnly.FromDateTime(app.Clock.GetLocalNow().DateTime);
        var cash = app.Get<ICashService>();
        Assert.True((await cash.OpenAsync(150, CashSession.LeftoverSource, string.Empty)).Succeeded);
        Assert.True((await cash.AddEntryAsync(CashEntryKind.Expense, 12.5m, "Café e copos")).Succeeded);
        var open = await receivables.SearchAsync(new ReceivableFilter());
        var received = await receivables.ReceiveAsync(new ReceiptDraft { Lines = Receivables.Allocate(open.Items, 50), ReceivedOn = today });
        Assert.True(received.Succeeded, received.ErrorMessage);

        await app.GoToAsync(StorePage.Receivables);
        var page = Assert.IsType<ReceivablesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => page.Items.Count > 0, "listar as parcelas");
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Receivables-com-parcelas");
        page.SetSelection(page.Items.Take(1).ToList());
        page.ReverseCommand.Execute(null);
        await CaptureDialogAsync<ReverseReceiptDialogViewModel>(app, $"{suffix}-dialogo-estornar");
        page.SetSelection(page.Items.ToList());
        page.ReceiveCommand.Execute(null);
        await CaptureDialogAsync<ReceiveDialogViewModel>(app, $"{suffix}-dialogo-receber-varias");

        await app.GoToAsync(StorePage.Cash);
        var register = Assert.IsType<CashViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => register.IsOpen, "mostrar o caixa aberto");
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Cash-aberto");
        register.AddEntryCommand.Execute(CashEntryKind.Withdrawal);
        await CaptureDialogAsync<CashEntryDialogViewModel>(app, $"{suffix}-dialogo-sangria");
        register.CloseCashCommand.Execute(null);
        await CaptureDialogAsync<CashCloseDialogViewModel>(app, $"{suffix}-dialogo-fechar-caixa");
        Assert.True((await cash.CloseAsync(187.5m, 100, string.Empty)).Succeeded);
        await app.WaitForAsync(() => !register.IsOpen, "mostrar o caixa fechado");
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Cash-fechado");
        register.OpenCashCommand.Execute(null);
        await CaptureDialogAsync<CashOpenDialogViewModel>(app, $"{suffix}-dialogo-abrir-caixa");
        register.SelectedSession = register.History[0];
        register.OpenSessionCommand.Execute(null);
        await CaptureDialogAsync<CashSessionDialogViewModel>(app, $"{suffix}-dialogo-caixa-anterior");

        await SuppliersAsync(app, suffix, today);
        await CustomPeriodsAsync(app, suffix);

        await app.GoToAsync(StorePage.Home);
        await Task.Delay(300);
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Home-com-contas");
    }

    /// <summary>Fornecedores e contas a pagar, com uma compra parcelada, o aluguel do ano e uma conta vencida.</summary>
    private static async Task SuppliersAsync(RunningStore app, string suffix, DateOnly today)
    {
        var supplier = await app.Get<ISupplierService>().SaveAsync(new Supplier
        {
            Name = "Calçados Sul",
            CompanyName = "Calçados Sul Indústria e Comércio Ltda",
            Document = "11222333000181",
            ContactName = "Marcos Vieira",
            Phone = "5133334444",
            WhatsApp = "51912345678",
            Email = "vendas@calcadossul.com.br",
            Address = "Rua das Fábricas, 1200",
            City = "Novo Hamburgo",
            State = "RS",
            PaymentTerms = "30/60/90 dias",
            LeadTimeDays = 15,
        });
        Assert.True(supplier.Succeeded, supplier.ErrorMessage);
        var bills = app.Get<IPayableService>();
        Assert.True((await bills.AddAsync(new PayableDraft
        {
            SupplierId = supplier.Value!.Id, Description = "Nota 889", Document = "889", Amount = 570, FirstDueOn = today.AddDays(20), Installments = 3,
        })).Succeeded);
        Assert.True((await bills.AddAsync(new PayableDraft { Category = PayableCategory.Energy, Amount = 180.4m, FirstDueOn = today.AddDays(-3) })).Succeeded);
        Assert.True((await bills.AddAsync(new PayableDraft
        {
            Category = PayableCategory.Rent, Amount = 1500, FirstDueOn = today.AddDays(5), Installments = 12, Mode = InstallmentMode.Repeat,
        })).Succeeded);

        await app.GoToAsync(StorePage.Suppliers);
        var suppliers = Assert.IsType<SuppliersViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => suppliers.Items.Count > 0, "listar os fornecedores");
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Suppliers-com-fornecedor");
        suppliers.SetSelection(suppliers.Items.Take(1).ToList());
        suppliers.EditCommand.Execute(null);
        await CaptureDialogAsync<SupplierDialogViewModel>(app, $"{suffix}-dialogo-fornecedor");
        suppliers.OpenCommand.Execute(null);
        await CaptureDialogAsync<SupplierFileDialogViewModel>(app, $"{suffix}-dialogo-ficha-fornecedor");

        await app.GoToAsync(StorePage.Payables);
        var payables = Assert.IsType<PayablesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => payables.Items.Count > 0, "listar as contas");
        await app.IdleAsync();
        Save(app, $"{suffix}-pagina-Payables-com-contas");
        payables.AddCommand.Execute(null);
        var draft = await app.DialogAsync<PayableDialogViewModel>();
        (draft.Amount, draft.Installments) = (900, PayableDialogViewModel.InstallmentChoices.Single(choice => choice.Value == 3));
        await CaptureDialogAsync<PayableDialogViewModel>(app, $"{suffix}-dialogo-nova-conta");
        payables.SetSelection(payables.Items.Take(2).ToList());
        payables.PayCommand.Execute(null);
        var pay = await app.DialogAsync<PayDialogViewModel>();
        (pay.Method, pay.Amount) = (PayDialogViewModel.Methods.Single(method => method.Value == PaymentMethod.Cash), 200);
        await CaptureDialogAsync<PayDialogViewModel>(app, $"{suffix}-dialogo-pagar-contas");

        var energy = (await bills.SearchAsync(new PayableFilter { Category = PayableCategory.Energy })).Items[0];
        Assert.True((await bills.PayAsync(new PaymentDraft { Lines = [new PayableLine(energy.Id, 100)], PaidOn = today })).Succeeded);
        await app.WaitForAsync(() => payables.Items.Any(row => row.Item.Paid > 0), "mostrar o pagamento");
        payables.SetSelection(payables.Items.Where(row => row.Item.Paid > 0).ToList());
        payables.ReverseCommand.Execute(null);
        await CaptureDialogAsync<ReversePayableDialogViewModel>(app, $"{suffix}-dialogo-estornar-pagamento");
        payables.SetSelection(payables.Items.Where(row => row.Item.Paid == 0).Take(1).ToList());
        payables.CancelCommand.Execute(null);
        await CaptureDialogAsync<CancelPayableDialogViewModel>(app, $"{suffix}-dialogo-cancelar-conta");
    }

    /// <summary>Cada filtro de período em "Escolher datas", com as duas datas preenchidas.</summary>
    private static async Task CustomPeriodsAsync(RunningStore app, string suffix)
    {
        await CaptureCustomPeriodAsync<SalesViewModel>(app, StorePage.Sales, page => page.Period, $"{suffix}-periodo-Sales");
        await CaptureCustomPeriodAsync<MovementsViewModel>(app, StorePage.Movements, page => page.Period, $"{suffix}-periodo-Movements");
        await CaptureCustomPeriodAsync<ReceivablesViewModel>(app, StorePage.Receivables, page => page.Due, $"{suffix}-periodo-Receivables");
        await CaptureCustomPeriodAsync<PayablesViewModel>(app, StorePage.Payables, page => page.Period, $"{suffix}-periodo-Payables");
        await CaptureCustomPeriodAsync<SuppliersViewModel>(app, StorePage.Suppliers, page => page.PurchasedIn, $"{suffix}-periodo-Suppliers");
        await CaptureCustomPeriodAsync<CashViewModel>(app, StorePage.Cash, page => page.HistoryPeriod, $"{suffix}-periodo-Cash");
        await CaptureCustomPeriodAsync<ExchangeViewModel>(app, StorePage.Exchange, page => page.Period, $"{suffix}-periodo-Exchange");
        await CaptureCustomPeriodAsync<ReportsViewModel>(app, StorePage.Reports, page => page.Period, $"{suffix}-periodo-Reports");

        await app.GoToAsync(StorePage.Suppliers);
        var suppliers = Assert.IsType<SuppliersViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => suppliers.Items.Count > 0, "listar os fornecedores");
        suppliers.SetSelection(suppliers.Items.Take(1).ToList());
        suppliers.OpenCommand.Execute(null);
        var file = await app.DialogAsync<SupplierFileDialogViewModel>();
        Choose(file.Period);
        await CaptureDialogAsync<SupplierFileDialogViewModel>(app, $"{suffix}-periodo-ficha-fornecedor");
    }

    private static async Task CaptureCustomPeriodAsync<T>(RunningStore app, StorePage page, Func<T, PeriodFilter> period, string name)
    {
        await app.GoToAsync(page);
        var filter = period(Assert.IsType<T>(app.Shell.CurrentPage));
        Choose(filter);
        await Task.Delay(300);
        await app.IdleAsync();
        Descendants(app.Window).OfType<PeriodPicker>().FirstOrDefault(picker => picker.IsVisible)?.BringIntoView();
        await app.IdleAsync();
        Save(app, name);
        filter.Reset();
        await app.IdleAsync();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static void Choose(PeriodFilter filter)
    {
        filter.Choose(PeriodKind.Custom);
        (filter.From, filter.To) = (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 14));
    }

    private static async Task CaptureDialogAsync<T>(RunningStore app, string name)
        where T : DialogViewModel
    {
        var dialog = await app.DialogAsync<T>();
        await Task.Delay(200);
        await app.IdleAsync();
        Save(app, name);
        dialog.Abandon();
        await app.WaitForAsync(() => !app.Shell.Dialogs.Open.Contains(dialog), $"fechar {typeof(T).Name}");
    }

    private static void Save(RunningStore app, string name)
    {
        var root = (FrameworkElement)app.Window.Content;
        root.UpdateLayout();
        var (width, height) = ((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight));
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(app.Window.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
            context.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(Folder!, name + ".png"));
        encoder.Save(stream);
    }
}
