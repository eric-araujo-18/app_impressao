using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Services;

/// <summary>Clientes e vendas: janelas oferecidas em mais de uma tela, cada uma com a permissão que exige.</summary>
public sealed class SalesCoordinator(
    ISaleService sales,
    ICustomerService customers,
    IReceivableService receivables,
    ISettingsService settings,
    ReceiptPrinter receipts,
    FinancePrinter finance,
    PageServices services,
    TimeProvider clock)
{
    private Customer? _requestedCustomer;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <returns>O cliente cadastrado, ou nulo quando o usuário desiste.</returns>
    public Task<Customer?> AddCustomerAsync() =>
        services.Guard.RunAsync(AccessRight.ManageCustomers, "cadastrar clientes", () => ShowCustomerAsync(new Customer()));

    /// <returns>O cliente gravado, ou nulo quando nada mudou.</returns>
    public Task<Customer?> EditCustomerAsync(int customerId) =>
        services.Guard.RunAsync(AccessRight.ManageCustomers, "alterar clientes", async () =>
            await FindCustomerAsync(customerId) is { } customer ? await ShowCustomerAsync(customer) : null);

    /// <summary>Abre a ficha: dados e histórico de compras.</summary>
    public async Task OpenCustomerAsync(int customerId)
    {
        if (await FindCustomerAsync(customerId) is { } customer)
        {
            var file = new CustomerFileDialogViewModel(customer, this, sales);
            await file.LoadAsync();
            await services.Dialogs.ShowAsync(file);
        }
    }

    /// <summary>Exclui o cliente. Com vendas no nome dele, só os dados pessoais são apagados e as vendas permanecem.</summary>
    public async Task DeleteCustomerAsync(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        await services.Guard.RunAsync(AccessRight.RemoveCustomers, "excluir clientes", async () =>
        {
            var count = (await sales.SearchAsync(new SaleFilter { CustomerId = customer.Id }, new PageRequest(0, 1))).TotalCount;
            var confirmed = count == 0
                ? await services.Dialogs.ConfirmAsync($"Excluir {customer.Name}?", "O cadastro deste cliente será apagado.", "Excluir", isDestructive: true)
                : await services.Dialogs.ConfirmAsync(
                    $"Apagar os dados de {customer.Name}?",
                    $"{(count == 1 ? "Há 1 venda" : $"Há {count} vendas")} no nome deste cliente. Elas continuam registradas, como "
                        + $"\"{Customer.AnonymousName}\", e o nome, o documento, os telefones, o e-mail, o endereço, o nascimento e as "
                        + "observações são apagados. Não é possível desfazer.",
                    "Apagar os dados",
                    isDestructive: true);
            if (confirmed)
            {
                var isGone = await customers.DeleteAsync(customer.Id);
                services.Notifications.ShowSuccess(isGone ? "Cliente excluído." : "Dados pessoais apagados. As vendas continuam registradas.");
            }
        });
    }

    /// <summary>Abre o caixa para uma venda nova.</summary>
    /// <param name="customer">Cliente já escolhido, como a partir da ficha dele; nulo mantém o da venda em andamento.</param>
    public void NewSale(Customer? customer = null)
    {
        _requestedCustomer = customer;
        services.Navigation.GoTo(StorePage.Checkout);
    }

    /// <summary>Cliente pedido por outra tela para a venda do caixa; devolve uma vez só.</summary>
    public Customer? TakeRequestedCustomer()
    {
        var customer = _requestedCustomer;
        _requestedCustomer = null;
        return customer;
    }

    /// <returns>O cliente escolhido ou cadastrado na hora, ou nulo quando o usuário desiste.</returns>
    public async Task<Customer?> PickCustomerAsync()
    {
        var picker = new CustomerPickerDialogViewModel(customers, AddCustomerAsync);
        await picker.SearchAsync();
        return await services.Dialogs.ShowAsync(picker);
    }

    /// <summary>Mostra a venda concluída, com o troco, e oferece o comprovante.</summary>
    public async Task ShowSaleDoneAsync(Sale sale, decimal change)
    {
        ArgumentNullException.ThrowIfNull(sale);
        await services.Dialogs.ShowAsync(new SaleDoneDialogViewModel(sale, change, () => receipts.PrintAsync(sale), () => finance.PrintCarne(sale)));
    }

    /// <summary>Imprime o comprovante da venda, com as devoluções e o cancelamento que houver.</summary>
    /// <returns>Verdadeiro quando foi enviado para a impressora.</returns>
    public async Task<bool> PrintReceiptAsync(int saleId)
    {
        if (await FindSaleAsync(saleId) is not { } sale || !await receipts.PrintAsync(sale))
        {
            return false;
        }

        services.Notifications.ShowSuccess($"Comprovante da venda {sale.NumberText} enviado para a impressora.");
        return true;
    }

    /// <summary>Mostra a venda, com os itens, os pagamentos, as devoluções e o que pode ser feito com ela.</summary>
    public async Task OpenSaleAsync(int saleId)
    {
        if (await FindSaleAsync(saleId) is { } sale)
        {
            await services.Dialogs.ShowAsync(new SaleDetailDialogViewModel(sale, this));
        }
    }

    /// <returns>A venda depois da devolução, ou nulo quando nada mudou.</returns>
    public Task<Sale?> ReturnAsync(int saleId) =>
        services.Guard.RunAsync(AccessRight.CancelSales, "registrar devoluções", async () =>
        {
            if (await FindSaleAsync(saleId) is not { } sale
                || await services.Dialogs.ShowAsync(new ReturnDialogViewModel(sale, sales, services.Dialogs)) is not { } changed)
            {
                return null;
            }

            var refund = changed.Returns.Count > 0 ? changed.Returns[^1].RefundAmount : 0;
            services.Notifications.ShowSuccess(refund > 0
                ? $"Devolução registrada. Devolva {BrazilianFormat.Money(refund)} ao cliente."
                : "Devolução registrada. Os itens voltaram ao estoque.");
            return changed;
        });

    /// <returns>A venda cancelada, ou nulo quando o usuário desiste.</returns>
    public Task<Sale?> CancelAsync(int saleId) =>
        services.Guard.RunAsync(AccessRight.CancelSales, "cancelar vendas", async () =>
        {
            if (await FindSaleAsync(saleId) is not { } sale
                || await services.Dialogs.ShowAsync(new CancelSaleDialogViewModel(sale, sales, services.Dialogs)) is not { } changed)
            {
                return null;
            }

            services.Notifications.ShowSuccess($"Venda {changed.NumberText} cancelada. Os itens voltaram ao estoque.");
            return changed;
        });

    /// <summary>Recebe parcelas: o cliente pagou uma ou mais, no todo ou em parte.</summary>
    /// <returns>O recebimento gravado, ou nulo quando nada mudou.</returns>
    public Task<ReceiptBatch?> ReceiveAsync(IReadOnlyList<Receivable> chosen) =>
        services.Guard.RunAsync(AccessRight.RegisterSales, "receber parcelas", async () =>
        {
            var open = chosen.Where(item => item.IsOpen).ToList();
            if (open.Count == 0)
            {
                services.Notifications.ShowInfo("As parcelas escolhidas já estão pagas.");
                return null;
            }

            var dialog = new ReceiveDialogViewModel(open, settings.Current.Store.PaymentMethods, receivables, Today, services.Dialogs);
            if (await services.Dialogs.ShowAsync(dialog) is not { } batch)
            {
                return null;
            }

            var remaining = batch.Lines.Sum(line => line.Open);
            services.Notifications.ShowSuccess(
                $"Recebimento de {BrazilianFormat.Money(batch.Amount)} registrado."
                    + (remaining > 0 ? $" Ainda falta {BrazilianFormat.Money(remaining)} nessas parcelas." : string.Empty),
                "Imprimir comprovante",
                () => finance.PrintReceipt(batch));
            return batch;
        });

    /// <summary>Recebe uma parte do pagamento de uma venda, a partir da venda aberta.</summary>
    /// <returns>A venda atualizada, ou nulo quando nada mudou.</returns>
    public async Task<Sale?> ReceiveAsync(int saleId, int paymentId)
    {
        var found = await receivables.SearchAsync(new ReceivableFilter { SaleId = saleId, View = ReceivableView.Open });
        var chosen = found.Items.Where(item => item.Payment.Id == paymentId).ToList();
        if (chosen.Count == 0)
        {
            services.Notifications.ShowInfo("Não há nada a receber desta parte do pagamento.");
            return null;
        }

        return await ReceiveAsync(chosen) is null ? null : await FindSaleAsync(saleId);
    }

    /// <summary>Parcelas em aberto de um cliente, das que vencem antes às que vencem depois.</summary>
    public Task<ReceivableList> GetOpenReceivablesAsync(int customerId) =>
        receivables.SearchAsync(new ReceivableFilter { CustomerId = customerId, View = ReceivableView.Open });

    /// <summary>Estorna um recebimento lançado por engano.</summary>
    /// <returns>Verdadeiro quando foi estornado.</returns>
    public async Task<bool> ReverseAsync(Receivable item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return await services.Guard.RunAsync(AccessRight.CancelSales, "estornar recebimentos", async () =>
        {
            if (!item.Payment.Receipts.Exists(receipt => receipt.IsActive))
            {
                services.Notifications.ShowInfo("Esta parcela não tem recebimento para estornar. O que foi pago no momento da venda só sai cancelando a venda.");
                return (bool?)null;
            }

            if (await services.Dialogs.ShowAsync(new ReverseReceiptDialogViewModel(item, receivables, services.Dialogs)))
            {
                services.Notifications.ShowSuccess("Recebimento estornado. A parcela voltou a ficar em aberto.");
                return true;
            }

            return null;
        }) == true;
    }

    /// <summary>Imprime o carnê da venda, com uma lâmina por parcela.</summary>
    /// <returns>Verdadeiro quando foi enviado para a impressora.</returns>
    public async Task<bool> PrintCarneAsync(int saleId)
    {
        if (await FindSaleAsync(saleId) is not { } sale)
        {
            return false;
        }

        if (!FinanceDocuments.HasCarne(sale))
        {
            services.Notifications.ShowInfo($"A venda {sale.NumberText} não tem carnê.");
            return false;
        }

        if (!finance.PrintCarne(sale))
        {
            return false;
        }

        services.Notifications.ShowSuccess($"Carnê da venda {sale.NumberText} enviado para a impressora.");
        return true;
    }

    /// <summary>Imprime o comprovante do último recebimento de uma parcela.</summary>
    /// <returns>Verdadeiro quando foi enviado para a impressora.</returns>
    public async Task<bool> PrintPaymentReceiptAsync(Receivable item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Payment.Receipts.Where(receipt => receipt.IsActive).MaxBy(receipt => receipt.RegisteredAtUtc) is not { } last)
        {
            services.Notifications.ShowInfo("Esta parcela ainda não tem pagamento registrado depois da venda.");
            return false;
        }

        if (await receivables.FindBatchAsync(last.BatchId) is not { } batch || !finance.PrintReceipt(batch))
        {
            return false;
        }

        services.Notifications.ShowSuccess("Comprovante de pagamento enviado para a impressora.");
        return true;
    }

    private Task<Customer?> ShowCustomerAsync(Customer customer) =>
        services.Dialogs.ShowAsync(new CustomerDialogViewModel(customer, customers, services.Dialogs));

    private async Task<Customer?> FindCustomerAsync(int customerId)
    {
        if (await customers.FindAsync(customerId) is { IsAnonymized: false } customer)
        {
            return customer;
        }

        services.Notifications.ShowError("Este cliente não existe mais.");
        services.Store.NotifyChanged();
        return null;
    }

    private async Task<Sale?> FindSaleAsync(int saleId)
    {
        if (await sales.FindAsync(saleId) is { } sale)
        {
            return sale;
        }

        services.Notifications.ShowError("Esta venda não foi encontrada.");
        services.Store.NotifyChanged();
        return null;
    }
}
