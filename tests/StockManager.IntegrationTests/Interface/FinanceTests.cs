using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Um dia de loja: abrir o caixa, vender no carnê, receber parcelas em A Receber, fazer uma sangria e fechar o caixa.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class FinanceTests(StoreHost host)
{
    [Fact]
    public Task Dia_com_caixa_carne_e_recebimento() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var dress = await app.AddAsync(new ProductFamily { Name = "Vestido de festa", Price = 300, Variations = [new()] }, stock: 5);
        var customer = (await app.Get<ICustomerService>().SaveAsync(new Customer { Name = "Maria Souza", Phone = "85987654321" })).Value!;
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { RequiresOpenCashRegister = true } });

        // Com o caixa fechado, a tela de venda avisa e leva ao caixa.
        await app.GoToAsync(StorePage.Checkout);
        var checkout = Assert.IsType<CheckoutViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => checkout.IsCashClosed, "avisar que o caixa está fechado");
        checkout.OpenCashCommand.Execute(null);
        var cash = await app.PageAsync<CashViewModel>();
        Assert.True(cash.IsClosed);
        app.AssertAccessible();

        // Abrir o caixa com 100,00 de troco.
        cash.OpenCashCommand.Execute(null);
        var opening = await app.DialogAsync<CashOpenDialogViewModel>();
        app.AssertAccessible();
        opening.Amount = 100;
        opening.Source = "Cofre";
        opening.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Caixa aberto com R$ 100,00 de troco");
        await app.WaitForAsync(() => cash.IsOpen && cash.ExpectedText == "R$ 100,00", "mostrar o caixa aberto");

        // Venda no carnê em 3 vezes, no nome da cliente.
        app.Get<SalesCoordinator>().NewSale(customer);
        checkout = await app.PageAsync<CheckoutViewModel>();
        await app.WaitForAsync(() => !checkout.IsCashClosed, "tirar o aviso do caixa fechado");
        checkout.Finder.Query = "vestido";
        Assert.True(await checkout.AddTypedAsync());
        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        finish.Payment!.Method = finish.Methods.Single(method => method.Value == PaymentMethod.Carne);
        Assert.True(finish.Payment.IsCarne);
        Assert.Equal(3, finish.Payment.CarneInstallments.Value);
        Assert.Equal(new DateOnly(2027, 1, 14), finish.Payment.DueDate);
        Assert.Equal("3 parcelas mensais de R$ 100,00, de 14/01/2027 a 14/03/2027.", finish.Payment.Schedule);
        Assert.Empty(finish.CustomerWarning);
        app.AssertAccessible();
        finish.SaveCommand.Execute(null);
        var done = await app.DialogAsync<SaleDoneDialogViewModel>();
        Assert.True(done.HasCarne);
        var printed = app.Desk.Printed.Count;
        done.PrintCarneCommand.Execute(null);
        await app.WaitForAsync(() => app.Desk.Printed.Count == printed + 1, "imprimir o carnê");
        done.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();

        // A Receber: as três parcelas, e a cliente paga 150,00 em dinheiro.
        await app.GoToAsync(StorePage.Receivables);
        var receivables = Assert.IsType<ReceivablesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => receivables.Items.Count == 3, "listar as parcelas do carnê");
        Assert.Equal(["1/3", "2/3", "3/3"], receivables.Items.Select(row => row.Installment));
        Assert.Equal("R$ 300,00", receivables.OpenText);
        app.AssertAccessible();
        receivables.SetSelection(receivables.Items.ToList());
        receivables.ReceiveCommand.Execute(null);
        var receive = await app.DialogAsync<ReceiveDialogViewModel>();
        Assert.Equal(("Receber de Maria Souza", 300m), (receive.Title, receive.Amount));
        receive.Amount = 150;
        Assert.Contains("Fica faltando R$ 150,00", receive.AllocationText, StringComparison.Ordinal);
        app.AssertAccessible();
        receive.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Recebimento de R$ 150,00 registrado");
        await app.WaitForAsync(() => receivables.OpenText == "R$ 150,00", "atualizar as parcelas");
        Assert.Equal(2, receivables.Items.Count);

        // O recebimento em dinheiro entra no caixa; uma sangria tira 50,00.
        await app.GoToAsync(StorePage.Cash);
        await app.WaitForAsync(() => cash.ExpectedText == "R$ 250,00", "somar o recebimento ao caixa");
        cash.AddEntryCommand.Execute(CashEntryKind.Withdrawal);
        var entry = await app.DialogAsync<CashEntryDialogViewModel>();
        app.AssertAccessible();
        entry.Amount = 50;
        entry.Description = "Depósito no banco";
        entry.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => cash.ExpectedText == "R$ 200,00", "tirar a sangria do caixa");
        Assert.Contains(cash.Events, row => row.Kind == "Sangria" && row.Description == "Depósito no banco");

        // Fechar: contados 195,00, faltam 5,00; ficam 100,00 de troco para amanhã.
        cash.CloseCashCommand.Execute(null);
        var closing = await app.DialogAsync<CashCloseDialogViewModel>();
        Assert.Equal("R$ 200,00", closing.ExpectedText);
        closing.Counted = 195;
        Assert.Contains("R$ 5,00", closing.DifferenceText, StringComparison.Ordinal);
        closing.LeftInDrawer = 100;
        app.AssertAccessible();
        closing.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => cash.IsClosed && cash.History.Count == 1, "fechar o caixa");
        Assert.Equal((195m, 100m), (cash.History[0].Session.CountedAmount, cash.History[0].Session.LeftInDrawer));

        // O caixa fechado fica guardado para consulta, com a conta, a contagem e os lançamentos.
        cash.SelectedSession = cash.History[0];
        cash.OpenSessionCommand.Execute(null);
        var detail = await app.DialogAsync<CashSessionDialogViewModel>();
        Assert.Equal(("Caixa 000001", "R$ 200,00", "R$ 195,00", "R$ 100,00"), (detail.Title, detail.ExpectedText, detail.CountedText, detail.LeftText));
        Assert.Equal(("R$ 150,00", "R$ 50,00"), (detail.CashReceiptsText, detail.WithdrawalsText));
        Assert.Equal(["Abertura", "Sangria", "Fechamento"], detail.Events.Select(row => row.Kind));
        Assert.Contains("5,00", detail.DifferenceText, StringComparison.Ordinal);
        app.AssertAccessible();
        detail.PrintCommand.Execute(null);
        await app.WaitForAsync(() => app.Desk.Printed.Count == printed + 2, "imprimir o resumo do caixa");
        detail.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();

        // Todos os caixas continuam guardados; a lista mostra os mais recentes e busca os outros quando pedidos.
        var service = app.Get<ICashService>();
        for (var day = 0; day < 30; day++)
        {
            Assert.True((await service.OpenAsync(0, string.Empty, string.Empty)).Succeeded);
            Assert.True((await service.CloseAsync(0, 0, string.Empty)).Succeeded);
        }

        Assert.True(cash.HandleShortcut(System.Windows.Input.Key.F5, System.Windows.Input.ModifierKeys.None));
        await app.WaitForAsync(() => cash.HistoryTotal == 31 && cash.History.Count == 30 && cash.HasMoreHistory, "listar os 30 caixas mais recentes");
        cash.ShowMoreHistoryCommand.Execute(null);
        await app.WaitForAsync(() => cash.History.Count == 31 && !cash.HasMoreHistory, "mostrar o caixa mais antigo");
        Assert.Equal("000001", cash.History[^1].Number);

        // A tela inicial mostra o que falta receber e o caixa fechado.
        await app.GoToAsync(StorePage.Home);
        var home = Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => home.CashStatusText == "Fechado", "mostrar o caixa na tela inicial");
        Assert.Equal("Nada vence nos próximos 7 dias", home.DueSoonCountText);
        Assert.Equal("Nenhuma parcela vencida", home.OverdueCountText);
        Assert.Equal(1, (await app.Get<ISaleService>().SearchAsync(new(), new(0, 5))).TotalCount);
        Assert.Equal(4, (await app.Get<ICatalogService>().FindAsync(dress.Id))!.Stock);
        app.AssertAccessible();

        // Perto do vencimento da segunda parcela, a tela inicial avisa, e "Ver parcelas" mostra só o que vence nos próximos 7 dias.
        app.Clock.Now = new DateTimeOffset(2027, 2, 10, 15, 0, 0, TimeSpan.Zero);
        Assert.True(home.HandleShortcut(System.Windows.Input.Key.F5, System.Windows.Input.ModifierKeys.None));
        await app.WaitForAsync(() => home.DueSoonCountText == "1 parcela nos próximos 7 dias", "avisar a parcela que vence na semana");
        home.ShowDueSoonCommand.Execute(null);
        await app.WaitForAsync(
            () => app.Shell.CurrentPage == receivables && receivables.Due.Option.Value == PeriodKind.Next7Days && receivables.Items.Count == 1,
            "abrir as parcelas da semana");
        Assert.Equal("2/3", receivables.Items[0].Installment);
    });
}
