using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Services;

/// <summary>Fornecedores e contas a pagar: janelas oferecidas em mais de uma tela, cada uma com a permissão que exige.</summary>
public sealed class FinanceCoordinator(
    ISupplierService suppliers,
    IPayableService payables,
    ICashService cash,
    SheetExporter sheets,
    PageServices services,
    TimeProvider clock)
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <param name="name">Nome já digitado, como no cadastro de produto.</param>
    /// <returns>O fornecedor cadastrado, ou nulo quando o usuário desiste.</returns>
    public Task<Supplier?> AddSupplierAsync(string name = "") =>
        services.Guard.RunAsync(AccessRight.ManageSuppliers, "cadastrar fornecedores", () => ShowSupplierAsync(new Supplier { Name = name }));

    /// <returns>O fornecedor gravado, ou nulo quando nada mudou.</returns>
    public Task<Supplier?> EditSupplierAsync(int supplierId) =>
        services.Guard.RunAsync(AccessRight.ManageSuppliers, "alterar fornecedores", async () =>
            await FindSupplierAsync(supplierId) is { } supplier ? await ShowSupplierAsync(supplier) : null);

    /// <summary>Abre a ficha: contato, produtos, compras e contas.</summary>
    public async Task OpenSupplierAsync(int supplierId)
    {
        if (await FindSupplierAsync(supplierId) is { } supplier)
        {
            var file = new SupplierFileDialogViewModel(supplier, suppliers, this, services.Access, clock);
            await file.LoadAsync();
            await services.Dialogs.ShowAsync(file);
        }
    }

    /// <summary>Exclui o fornecedor. Com produtos, compras ou contas, ele é só desativado, e o histórico continua.</summary>
    public async Task DeleteSupplierAsync(Supplier supplier)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        await services.Guard.RunAsync(AccessRight.ManageSuppliers, "excluir fornecedores", async () =>
        {
            if (!await services.Dialogs.ConfirmAsync(
                $"Excluir {supplier.Name}?",
                "Se ele tiver produtos, compras ou contas na loja, o cadastro é só desativado: deixa de aparecer nas escolhas, e o histórico continua.",
                "Excluir",
                isDestructive: true))
            {
                return;
            }

            var result = await suppliers.RemoveAsync(supplier.Id);
            if (!result.Succeeded)
            {
                services.Notifications.ShowError(result.ErrorMessage);
                return;
            }

            services.Notifications.ShowSuccess(result.Value
                ? "Fornecedor excluído."
                : $"{supplier.Name} tem histórico na loja: o cadastro foi desativado. Para usá-lo de novo, altere o cadastro e marque Ativo.");
        });
    }

    /// <summary>Lança uma conta, que pode virar várias parcelas.</summary>
    /// <param name="supplier">Fornecedor já escolhido, como a partir da ficha dele.</param>
    /// <returns>As contas lançadas, ou nulo quando o usuário desiste.</returns>
    public Task<IReadOnlyList<Payable>?> AddPayableAsync(Supplier? supplier = null) =>
        services.Guard.RunAsync(AccessRight.ManagePayables, "lançar contas a pagar", async () =>
        {
            var dialog = new PayableDialogViewModel(
                null, await suppliers.GetActiveAsync(), supplier?.Id, payables, () => AddSupplierAsync(), Today, services.Dialogs);
            if (await services.Dialogs.ShowAsync(dialog) is not { Count: > 0 } added)
            {
                return null;
            }

            services.Notifications.ShowSuccess(added.Count == 1
                ? $"Conta de {BrazilianFormat.Money(added[0].Amount)} lançada, com vencimento em {BrazilianFormat.Date(added[0].DueOn)}."
                : $"{added.Count} parcelas lançadas, de {BrazilianFormat.Date(added[0].DueOn)} a {BrazilianFormat.Date(added[^1].DueOn)}, "
                    + $"total de {BrazilianFormat.Money(added.Sum(payable => payable.Amount))}.");
            return added;
        });

    /// <returns>A conta alterada, ou nulo quando nada mudou.</returns>
    public Task<Payable?> EditPayableAsync(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        return services.Guard.RunAsync(AccessRight.ManagePayables, "alterar contas a pagar", async () =>
        {
            if (payable.IsCancelled)
            {
                services.Notifications.ShowInfo("Esta conta foi cancelada e não pode mais ser alterada.");
                return null;
            }

            var dialog = new PayableDialogViewModel(
                payable, await suppliers.GetActiveAsync(), payable.SupplierId, payables, () => AddSupplierAsync(), Today, services.Dialogs);
            if (await services.Dialogs.ShowAsync(dialog) is not [var changed])
            {
                return null;
            }

            services.Notifications.ShowSuccess("Conta alterada.");
            return changed;
        });
    }

    /// <summary>Paga uma ou mais contas, no todo ou em parte.</summary>
    /// <returns>As contas pagas, ou nulo quando nada mudou.</returns>
    public Task<IReadOnlyList<Payable>?> PayAsync(IReadOnlyList<Payable> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return services.Guard.RunAsync(AccessRight.ManagePayables, "pagar contas", async () =>
        {
            var open = chosen.Where(payable => payable.IsOpen).ToList();
            if (open.Count == 0)
            {
                services.Notifications.ShowInfo("As contas escolhidas já estão pagas ou foram canceladas.");
                return null;
            }

            var isCashOpen = (await cash.GetStateAsync()).IsOpen;
            var dialog = new PayDialogViewModel(open, isCashOpen, payables, Today, services.Dialogs);
            if (await services.Dialogs.ShowAsync(dialog) is not { } paid)
            {
                return null;
            }

            // O que falta é das contas escolhidas, como a janela mostrou, e não só das que receberam parte do valor.
            var amount = dialog.Amount ?? 0;
            var remaining = dialog.Total - amount;
            var drawer = dialog.IsCash && dialog.IsCashOpen && dialog.FromCashRegister ? " A saída foi lançada no caixa como despesa." : string.Empty;
            services.Notifications.ShowSuccess(
                $"Pagamento de {BrazilianFormat.Money(amount)} registrado.{drawer}"
                    + (remaining > 0 ? $" Ainda falta {BrazilianFormat.Money(remaining)} nessas contas." : string.Empty));
            return paid;
        });
    }

    /// <summary>Estorna um pagamento lançado por engano.</summary>
    /// <returns>Verdadeiro quando foi estornado.</returns>
    public async Task<bool> ReversePaymentAsync(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        return await services.Guard.RunAsync(AccessRight.ManagePayables, "estornar pagamentos de contas", async () =>
        {
            if (!payable.Payments.Exists(payment => payment.IsActive))
            {
                services.Notifications.ShowInfo("Esta conta não tem pagamento para estornar.");
                return (bool?)null;
            }

            if (await services.Dialogs.ShowAsync(new ReversePayableDialogViewModel(payable, payables, services.Dialogs)) is not { } reversed)
            {
                return null;
            }

            services.Notifications.ShowSuccess(reversed.CameFromCashRegister
                ? "Pagamento estornado e a conta voltou a ficar em aberto. Se o dinheiro voltou para a gaveta, lance um reforço no Caixa."
                : "Pagamento estornado. A conta voltou a ficar em aberto.");
            return true;
        }) == true;
    }

    /// <summary>Cancela uma conta lançada por engano ou que não vai mais ser paga.</summary>
    /// <returns>Verdadeiro quando foi cancelada.</returns>
    public async Task<bool> CancelPayableAsync(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        return await services.Guard.RunAsync(AccessRight.ManagePayables, "cancelar contas a pagar", async () =>
        {
            if (payable.IsCancelled)
            {
                services.Notifications.ShowInfo("Esta conta já está cancelada.");
                return (bool?)null;
            }

            if (payable.Paid > 0)
            {
                services.Notifications.ShowInfo("Esta conta tem pagamento registrado. Estorne o pagamento antes de cancelar a conta.");
                return null;
            }

            if (!await services.Dialogs.ShowAsync(new CancelPayableDialogViewModel(payable, payables, services.Dialogs)))
            {
                return null;
            }

            services.Notifications.ShowSuccess("Conta cancelada. Ela continua na lista, marcada como cancelada.");
            return true;
        }) == true;
    }

    /// <summary>Grava em planilha o que a tela mostra.</summary>
    public Task<bool> ExportAsync(ExportRequest request) => sheets.ExportAsync(request);

    private Task<Supplier?> ShowSupplierAsync(Supplier supplier) =>
        services.Dialogs.ShowAsync(new SupplierDialogViewModel(supplier, suppliers, services.Dialogs));

    private async Task<Supplier?> FindSupplierAsync(int supplierId)
    {
        if (await suppliers.FindAsync(supplierId) is { } supplier)
        {
            return supplier;
        }

        services.Notifications.ShowError("Este fornecedor não existe mais.");
        services.Store.NotifyChanged();
        return null;
    }
}
