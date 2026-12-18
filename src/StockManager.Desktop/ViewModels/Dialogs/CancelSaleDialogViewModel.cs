using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Cancelamento de uma venda, com justificativa. A venda continua no histórico.</summary>
public sealed partial class CancelSaleDialogViewModel : EditorDialogViewModel<Sale>
{
    private readonly Sale _sale;
    private readonly ISaleService _sales;

    public CancelSaleDialogViewModel(Sale sale, ISaleService sales, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(sale);
        _sale = sale;
        _sales = sales;
        TrackChanges();
    }

    public override string Title => $"Cancelar a venda {_sale.NumberText}";

    public override double Width => 540;

    public static IReadOnlyList<string> Reasons { get; } =
        ["Desistência do cliente", "Venda registrada por engano", "Venda registrada em duplicidade", "Pagamento não aprovado"];

    public static string Explanation =>
        "Os itens que ainda não tinham voltado ao estoque voltam agora. A venda continua no histórico, marcada como cancelada, e não pode ser reaberta.";

    /// <summary>Lembra o operador do dinheiro que precisa voltar para o cliente.</summary>
    public string RefundText => _sale.NetReceived > 0
        ? $"Foram informados {BrazilianFormat.Money(_sale.NetReceived)} recebidos nesta venda. Devolva esse valor ao cliente fora do StockManager."
        : string.Empty;

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    protected override Task<OperationResult<Sale>> SubmitAsync() => _sales.CancelAsync(_sale.Id, Reason);
}
