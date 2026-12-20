using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>
/// Uma compra do começo ao fim pelas telas: cadastrar o fornecedor, dar entrada na mercadoria com a nota e o custo, lançar a nota em
/// parcelas, pagar parte, estornar, cancelar e gravar as planilhas.
/// </summary>
[Collection(InterfaceGroup.Name)]
public sealed class SupplierPagesTests(StoreHost host)
{
    [Fact]
    public Task Compra_do_fornecedor_da_entrada_ate_as_contas_pagas() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var folder = Path.Combine(app.Location.DataDirectory, "Planilhas");
        Directory.CreateDirectory(folder);

        // Fornecedor só com o nome, as condições e o prazo de entrega; o prazo não aceita fração.
        await app.GoToAsync(StorePage.Suppliers);
        var suppliers = Assert.IsType<SuppliersViewModel>(app.Shell.CurrentPage);
        app.AssertAccessible();
        suppliers.AddCommand.Execute(null);
        var form = await app.DialogAsync<SupplierDialogViewModel>();
        app.AssertAccessible();
        (form.Name, form.PaymentTerms, form.LeadTimeDays) = ("Calçados Sul", "30/60/90 dias", 15.5m);
        form.SaveCommand.Execute(null);
        await app.WaitForAsync(() => form.Issues.Count > 0, "recusar o prazo com fração");
        Assert.Equal("supplier.lead.range", form.Issues[0].Code);
        form.LeadTimeDays = 15;
        form.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Calçados Sul foi cadastrado.");
        await app.WaitForAsync(() => suppliers.Items.Count == 1, "listar o fornecedor");
        Assert.Equal(("30/60/90 dias", "15 dias", "—"), (suppliers.Items[0].Terms, suppliers.Items[0].LeadTime, suppliers.Items[0].Open));

        // A entrada da mercadoria já vem com o fornecedor e o custo do produto, e guarda o número da nota.
        await app.AddAsync(new ProductFamily { Name = "Tênis de corrida", Price = 199.9m, Cost = 90, Supplier = "calçados sul", Variations = [new()] });
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 1, "listar o tênis");
        products.SetSelection(products.Items.ToList());
        products.EnterStockCommand.Execute(null);
        var entry = await app.DialogAsync<StockEntryDialogViewModel>();
        Assert.Equal(("Calçados Sul", 90m, true), (entry.Supplier.Name, entry.UnitCost!.Value, entry.ShowsPurchaseCost));
        (entry.Quantity, entry.UnitCost, entry.Document) = (6, 95, "889");
        Assert.Equal("Total desta entrada: R$ 570,00", entry.PurchaseTotalText);
        app.AssertAccessible();
        entry.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Estoque de Tênis de corrida");

        // A nota vira 3 parcelas, lançadas a partir do fornecedor.
        await app.GoToAsync(StorePage.Suppliers);
        await app.WaitForAsync(() => suppliers.Items.Count == 1 && suppliers.Items[0].Products == "1", "contar o produto do fornecedor");
        suppliers.SetSelection(suppliers.Items.ToList());
        suppliers.AddPayableCommand.Execute(null);
        var bill = await app.DialogAsync<PayableDialogViewModel>();
        Assert.Equal(("Calçados Sul", "Mercadorias"), (bill.Supplier.Name, bill.Category.Name));
        Assert.Contains("30/60/90 dias", bill.SupplierTerms, StringComparison.Ordinal);
        (bill.Document, bill.Amount, bill.FirstDueOn) = ("889", 570, new DateOnly(2027, 1, 13));
        bill.Installments = PayableDialogViewModel.InstallmentChoices.Single(choice => choice.Value == 3);
        Assert.Equal("Valor total", bill.AmountLabel);
        Assert.Equal(["13/01/2027 R$ 190,00", "13/02/2027 R$ 190,00", "13/03/2027 R$ 190,00"], bill.Preview.Select(row => $"{row.DueDate} {row.Amount}"));
        app.AssertAccessible();
        bill.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("3 parcelas lançadas, de 13/01/2027 a 13/03/2027, total de R$ 570,00.");
        await app.WaitForAsync(() => suppliers.Items[0].Open == "R$ 570,00", "mostrar o que se deve ao fornecedor");

        // A ficha reúne a compra e as contas, e grava a planilha das compras.
        suppliers.OpenCommand.Execute(null);
        var file = await app.DialogAsync<SupplierFileDialogViewModel>();
        Assert.Equal(("R$ 570,00", "1 entrada, 6 un.", "R$ 570,00", 3), (file.PurchasedText, file.PurchasedDetail, file.OpenText, file.Payables.Count));
        Assert.Equal("NF 889", Assert.Single(file.Purchases).Document);
        app.AssertAccessible();
        app.Desk.NextPath = Path.Combine(folder, "compras");
        file.ExportPurchasesCommand.Execute(null);
        await app.NotificationAsync("Planilha de compras gravada, com 1 linha.");
        Assert.True(File.Exists(Path.Combine(folder, "compras.xlsx")));
        file.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();

        // Pagar 250 em Pix quita a primeira parcela e paga parte da segunda.
        await app.GoToAsync(StorePage.Payables);
        var payables = Assert.IsType<PayablesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => payables.Items.Count == 3, "listar as parcelas");
        Assert.Equal(("R$ 570,00", "R$ 0,00"), (payables.OpenText, payables.OverdueText));
        app.AssertAccessible();
        payables.SetSelection(payables.Items.ToList());
        payables.PayCommand.Execute(null);
        var pay = await app.DialogAsync<PayDialogViewModel>();
        Assert.Equal(("Pagar a Calçados Sul", "R$ 570,00"), (pay.Title, pay.TotalText));
        pay.Amount = 250;
        Assert.Contains("Fica faltando R$ 320,00", pay.AllocationText, StringComparison.Ordinal);
        pay.Method = PayDialogViewModel.Methods.Single(method => method.Value == PaymentMethod.Pix);
        app.AssertAccessible();
        pay.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Pagamento de R$ 250,00 registrado. Ainda falta R$ 320,00 nessas contas.");
        await app.WaitForAsync(() => payables.OpenText == "R$ 320,00" && payables.Items.Count == 2, "tirar a parcela paga das abertas");
        Assert.Equal(["Paga em parte", "A vencer"], payables.Items.Select(row => row.Status));

        // O estorno pede o motivo e devolve o valor às parcelas.
        payables.SetSelection(payables.Items.Take(1).ToList());
        payables.ReverseCommand.Execute(null);
        var reverse = await app.DialogAsync<ReversePayableDialogViewModel>();
        app.AssertAccessible();
        reverse.SaveCommand.Execute(null);
        await app.WaitForAsync(() => reverse.Issues.Count > 0, "pedir o motivo do estorno");
        reverse.Reason = "Pix devolvido pelo banco";
        reverse.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Pagamento estornado.");
        await app.WaitForAsync(() => payables.OpenText == "R$ 570,00" && payables.Items.Count == 3, "voltar as parcelas");

        // A última parcela é cancelada, sem precisar de motivo, e continua visível entre as canceladas.
        payables.SetSelection(payables.Items.Skip(2).ToList());
        payables.CancelCommand.Execute(null);
        var cancel = await app.DialogAsync<CancelPayableDialogViewModel>();
        app.AssertAccessible();
        cancel.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Conta cancelada.");
        await app.WaitForAsync(() => payables.Items.Count == 2, "tirar a cancelada das abertas");
        payables.ViewFilter = PayablesViewModel.Views.Single(view => view.Value == PayableView.Cancelled);
        await app.WaitForAsync(() => payables.Items.Count == 1 && payables.Items[0].Status == "Cancelada", "mostrar as canceladas");

        // Todas as contas, e os pagamentos do mês, em planilha.
        payables.ViewFilter = PayablesViewModel.Views.Single(view => view.Value == PayableView.All);
        await app.WaitForAsync(() => payables.Items.Count == 3, "mostrar todas");
        app.Desk.NextPath = Path.Combine(folder, "contas");
        payables.ExportCommand.Execute(null);
        await app.NotificationAsync("Planilha de contas a pagar gravada, com 3 linhas.");
        app.Desk.NextPath = Path.Combine(folder, "pagamentos");
        payables.ExportPaymentsCommand.Execute(null);
        await app.NotificationAsync("Planilha de contas pagas gravada, com 2 linhas.");

        // A tela inicial avisa o que vence: a primeira parcela vence em 13/01, fora dos próximos 7 dias.
        await app.GoToAsync(StorePage.Home);
        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.Payables is not null, "resumir as contas a pagar");
        Assert.Equal(("R$ 0,00", "Nada vence nos próximos 7 dias", false), (home.PayablesText, home.PayablesDetailText, home.HasOverduePayables));

        // Uma conta de luz esquecida aparece como vencida, e o atalho da tela inicial leva até ela.
        var today = DateOnly.FromDateTime(app.Clock.GetLocalNow().DateTime);
        var energy = new PayableDraft { Category = PayableCategory.Energy, Amount = 180, FirstDueOn = today.AddDays(-1) };
        Assert.True((await app.Get<IPayableService>().AddAsync(energy)).Succeeded);
        await app.WaitForAsync(() => home.HasOverduePayables, "avisar a conta vencida");
        Assert.Equal(("R$ 180,00", "1 conta vencida"), (home.PayablesText, home.PayablesDetailText));
        home.ShowPayablesCommand.Execute(null);
        await app.WaitForAsync(
            () => app.Shell.CurrentPage == payables && payables.ViewFilter.Value == PayableView.Overdue && payables.Items.Count == 1, "abrir as vencidas");
        Assert.Equal(("Energia elétrica", "1 dia de atraso"), (payables.Items[0].Title, payables.Items[0].Late));
        app.AssertAccessible();
    });
}
