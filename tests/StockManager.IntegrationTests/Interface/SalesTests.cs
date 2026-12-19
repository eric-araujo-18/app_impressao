using System.Windows.Documents;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Clientes, caixa, comprovante, recebimentos, devoluções e cancelamentos pela interface.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class SalesTests(StoreHost host)
{
    /// <summary>CPF de exemplo com dígitos verificadores corretos.</summary>
    private const string ValidCpf = "529.982.247-25";

    [Fact]
    public Task Cliente_compra_com_desconto_e_pagamento_dividido_e_a_ficha_mostra_o_historico() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var shirt = await app.AddAsync(SampleStore.Shirt, stock: 5);
        var belt = await app.AddAsync(SampleStore.Belt, stock: 2);
        var beltCode = (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0].Barcode;

        await app.GoToAsync(StorePage.Customers);
        var customers = Assert.IsType<CustomersViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => customers.IsEmpty, "mostrar a lista vazia");
        app.AssertAccessible();

        customers.AddCommand.Execute(null);
        var form = await app.DialogAsync<CustomerDialogViewModel>();
        app.AssertAccessible();
        (form.Name, form.Document, form.WhatsApp) = ("Ana Souza", "123.456.789-00", "11912345678");
        form.SaveCommand.Execute(null);
        await app.WaitForAsync(() => form.Issues.Count > 0, "recusar o CPF");
        Assert.Equal("customer.document.cpf", form.Issues[0].Code);
        form.Document = ValidCpf;
        form.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => customers.Items.Count == 1, "listar a cliente");
        Assert.Equal((ValidCpf, "(11) 91234-5678"), (customers.Items[0].Document, customers.Items[0].Phone));

        // Caixa: o cinto pelo leitor, a camiseta pela pesquisa.
        customers.SetSelection(customers.Items.ToList());
        customers.SellCommand.Execute(null);
        var checkout = await app.PageAsync<CheckoutViewModel>();
        Assert.Equal("Ana Souza", checkout.CustomerText);
        app.AssertAccessible();
        checkout.Finder.Query = beltCode;
        Assert.True(await checkout.AddTypedAsync());
        checkout.Finder.Query = "camiseta preta";
        Assert.False(await checkout.AddTypedAsync());
        Assert.Equal(2, checkout.Finder.Matches.Count);
        checkout.AddMatchCommand.Execute(checkout.Finder.Matches.Single(match => match.Name.Contains("· P ·", StringComparison.Ordinal)));
        Assert.Equal(2, checkout.Items.Count);
        var shirtLine = checkout.Items[1];
        shirtLine.Quantity = 2;
        Assert.Equal((248.80m, "R$ 119,80"), (checkout.Total, shirtLine.TotalText));
        Assert.Equal("2 produtos · 3 unidades", checkout.CountText);
        app.AssertAccessible();

        // Finalizar: desconto na venda, parte no PIX e parte em dinheiro, que ficou para depois.
        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        Assert.Equal(("Ana Souza", "R$ 248,80"), (finish.CustomerText, finish.TotalText));
        finish.DiscountValue = 12.90m;
        Assert.Equal(235.90m, finish.Total);
        Assert.Empty(finish.DiscountWarning);
        Assert.Equal(235.90m, finish.Payment!.Amount);

        finish.Payment.Amount = 100;
        finish.AddPaymentCommand.Execute(null);
        Assert.True(finish.IsSplit);
        var cash = finish.Payments[1];
        Assert.Equal((PaymentMethod.Cash, 135.90m), (cash.Method.Value, cash.Amount));
        cash.Received = 35.90m;
        Assert.Empty(finish.BalanceText);
        Assert.Empty(finish.ChangeText);
        Assert.Equal("Fica para receber depois: R$ 100,00, no nome de Ana Souza. Acompanhe em A Receber.", finish.PendingText);
        app.AssertAccessible();
        finish.SaveCommand.Execute(null);
        var done = await app.DialogAsync<SaleDoneDialogViewModel>();
        Assert.Equal(("Venda 000001 concluída", "R$ 235,90"), (done.Title, done.TotalText));
        Assert.Equal("Ficou para receber depois: R$ 100,00.", done.PendingText);
        app.AssertAccessible();
        done.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Empty(checkout.Items);
        Assert.Equal(Sale.UnidentifiedCustomer, checkout.CustomerText);
        Assert.Equal("Última venda: 000001, R$ 235,90", checkout.LastSaleText);
        await app.GoToAsync(StorePage.Customers);
        await app.WaitForAsync(() => customers.Items.Count == 1, "voltar à lista de clientes");
        customers.SetSelection(customers.Items.ToList());

        var stock = (await app.Get<ICatalogService>().FindAsync(shirt.Id))!.Variations.Single(variation => variation.Id == shirtLine.Product.Id).Stock;
        Assert.Equal(3, stock);
        Assert.Equal(1, (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0].Stock);

        // A ficha mostra a compra; dela se chega à venda e ao recebimento do que faltava.
        customers.OpenCommand.Execute(null);
        var file = await app.DialogAsync<CustomerFileDialogViewModel>();
        Assert.Equal(("1 compra", "R$ 235,90", "R$ 100,00"), (file.PurchasesText, file.BoughtText, file.OutstandingText));
        var entry = Assert.Single(file.History);
        // O desconto da venda é repartido entre os itens, na proporção do valor de cada um.
        Assert.Contains("2 × Camiseta básica · P · Preta: R$ 113,59", entry.Items);
        Assert.Equal("Parcialmente pago", entry.Payment);
        app.AssertAccessible();

        file.OpenSaleCommand.Execute(entry);
        var detail = await app.DialogAsync<SaleDetailDialogViewModel>();
        Assert.Equal(("Ana Souza", "Concluída", "Parcialmente pago"), (detail.Customer, detail.Status, detail.Payment));
        app.AssertAccessible();
        detail.ReceiveCommand.Execute(detail.Payments[1]);
        var receipt = await app.DialogAsync<ReceiveDialogViewModel>();
        app.AssertAccessible();
        receipt.ReceiveAllCommand.Execute(null);
        receipt.SaveCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.Dialogs.Open[^1] == detail && detail.Payment == "Pago", "atualizar a venda");
        detail.DoneCommand.Execute(null);
        await app.WaitForAsync(() => file.OutstandingText == "R$ 0,00", "atualizar a ficha");
        file.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();

        // A cliente pede para ter os dados apagados: a venda fica, sem identificação.
        customers.DeleteCommand.Execute(null);
        await app.AnswerAsync(true);
        await app.NotificationAsync("Dados pessoais apagados");
        await app.WaitForAsync(() => customers.IsEmpty, "tirar a cliente da lista");
        var sale = (await app.Get<ISaleService>().SearchAsync(new SaleFilter(), new PageRequest(0, 5))).Items.Single();
        Assert.Equal((Customer.AnonymousName, PaymentStatus.Paid), (sale.CustomerName, sale.PaymentStatus));
    });

    [Fact]
    public Task Funcionario_vende_com_desconto_autorizado_e_devolucao_e_cancelamento_voltam_ao_estoque() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var belt = await app.AddAsync(SampleStore.Belt, stock: 3);
        var beltCode = (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0].Code;
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);

        await app.GoToAsync(StorePage.Sales);
        var sales = Assert.IsType<SalesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => sales.IsEmpty, "mostrar a lista vazia");
        app.AssertAccessible();
        sales.AddCommand.Execute(null);
        var checkout = await app.PageAsync<CheckoutViewModel>();
        Assert.Equal(Sale.UnidentifiedCustomer, checkout.CustomerText);

        // Cliente novo cadastrado sem sair da venda.
        checkout.ChooseCustomerCommand.Execute(null);
        var picker = await app.DialogAsync<CustomerPickerDialogViewModel>();
        Assert.Empty(picker.Results);
        app.AssertAccessible();
        picker.CreateCommand.Execute(null);
        var form = await app.DialogAsync<CustomerDialogViewModel>();
        form.Name = "Bruno Lima";
        form.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => checkout.CustomerText == "Bruno Lima", "voltar para a venda com o cliente");

        // O leitor lê duas vezes o mesmo código: a quantidade soma. O atacado não vale para quem não chegou ao mínimo.
        checkout.Finder.Query = beltCode;
        Assert.True(await checkout.AddTypedAsync());
        checkout.Finder.Query = beltCode;
        Assert.True(await checkout.AddTypedAsync());
        var line = Assert.Single(checkout.Items);
        Assert.Equal((2m, false, "R$ 258,00"), (line.Quantity, line.IsWholesale, checkout.TotalText));

        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        finish.DiscountType = FinishSaleDialogViewModel.DiscountTypes[1];
        finish.DiscountValue = 20;
        Assert.Contains("será pedida a autorização", finish.DiscountWarning, StringComparison.Ordinal);
        Assert.Equal(206.40m, finish.Total);

        // Em dinheiro, o cliente entrega mais: a diferença é o troco.
        finish.Payment!.Method = finish.Methods.Single(method => method.Value == PaymentMethod.Cash);
        Assert.Equal("Valor entregue pelo cliente", finish.Payment.ReceivedLabel);
        finish.Payment.Received = 210;
        Assert.Equal(("R$ 3,60", string.Empty), (finish.ChangeText, finish.PendingText));
        finish.SaveCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.StartsWith("Davi não tem permissão para conceder desconto acima do limite.", authorization.Message, StringComparison.Ordinal);
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);

        // O comprovante sai pela janela de impressão do Windows, aqui substituída: nada chega a uma impressora.
        var done = await app.DialogAsync<SaleDoneDialogViewModel>();
        Assert.Equal(("R$ 3,60", "Dinheiro"), (done.ChangeText, done.PaymentText));
        done.PrintCommand.Execute(null);
        await app.WaitForAsync(() => app.Desk.Printed.Count == 1, "imprimir o comprovante");
        Assert.Equal("Comprovante enviado para a impressora.", done.PrintedText);
        var receipt = ReceiptText(app.Desk.Printed[0].Document);
        foreach (var expected in (string[])["COMPROVANTE DE VENDA", "Venda 000001", "Bruno Lima", "Cinto de couro", "TOTAL", "R$ 206,40",
            "Recebido em dinheiro: R$ 210,00. Troco: R$ 3,60.", "Documento sem valor fiscal"])
        {
            Assert.Contains(expected, receipt, StringComparison.Ordinal);
        }

        done.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.GoToAsync(StorePage.Sales);
        await app.WaitForAsync(() => sales.Items.Count == 1, "listar a venda");
        var sale = sales.Items[0].Sale;
        Assert.Equal(("Carla", "Bruno Lima"), (sale.DiscountAuthorizedBy, sale.CustomerName));
        Assert.False(app.Shell.Access.Has(AccessRight.AuthorizeDiscounts));
        Assert.Equal(1, await StockAsync(app, belt));

        // Devolução de um dos dois, com autorização.
        sales.SetSelection(sales.Items.ToList());
        sales.ReturnItemsCommand.Execute(null);
        authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
        var giveBack = await app.DialogAsync<ReturnDialogViewModel>();
        app.AssertAccessible();
        giveBack.Lines[0].Quantity = 1;
        Assert.Equal("R$ 103,20", giveBack.AmountText);
        giveBack.SaveCommand.Execute(null);
        await app.WaitForAsync(() => giveBack.Issues.Count > 0, "pedir o motivo");
        Assert.Equal("sale.return.reason", giveBack.Issues[0].Code);
        giveBack.Reason = ReturnDialogViewModel.Reasons[0];
        giveBack.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Devolução registrada.");
        Assert.Equal(2, await StockAsync(app, belt));
        await app.WaitForAsync(() => sales.Items[0].Status == "Devolvida parcialmente", "atualizar a lista");

        // Cancelamento do que restou.
        sales.SetSelection(sales.Items.ToList());
        sales.CancelSaleCommand.Execute(null);
        authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
        var cancel = await app.DialogAsync<CancelSaleDialogViewModel>();
        app.AssertAccessible();
        cancel.SaveCommand.Execute(null);
        await app.WaitForAsync(() => cancel.Issues.Count > 0, "pedir a justificativa");
        Assert.Equal("sale.cancel.reason", cancel.Issues[0].Code);
        cancel.Reason = "Desistência do cliente";
        cancel.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal(3, await StockAsync(app, belt));

        sales.SetSelection(sales.Items.ToList());
        Assert.False(sales.CancelSaleCommand.CanExecute(null));
        sales.OpenCommand.Execute(null);
        var detail = await app.DialogAsync<SaleDetailDialogViewModel>();
        Assert.Equal("Cancelada", detail.Status);
        Assert.Single(detail.Returns);
        Assert.Contains("Desistência do cliente", detail.Cancellation, StringComparison.Ordinal);
        Assert.Contains("autorizado por Carla", detail.Cancellation, StringComparison.Ordinal);
        Assert.False(detail.ReturnItemsCommand.CanExecute(null));
        app.AssertAccessible();
        detail.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
    });

    private static async Task<decimal> StockAsync(RunningStore app, ProductFamily family) =>
        (await app.Get<ICatalogService>().FindAsync(family.Id))!.Variations[0].Stock;

    /// <summary>Texto do comprovante, como sairia no papel.</summary>
    internal static string ReceiptText(FlowDocument document) => new TextRange(document.ContentStart, document.ContentEnd).Text;
}
