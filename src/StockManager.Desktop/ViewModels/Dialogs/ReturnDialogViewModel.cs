using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Item que pode voltar, com a quantidade devolvida agora.</summary>
public sealed partial class ReturnLineViewModel(SaleItem item) : ObservableObject
{
    public SaleItem Item => item;

    public string Description => item.Description;

    public string Sold => SaleText.Quantity(item.Quantity, item.Unit);

    public string Returnable => SaleText.Quantity(item.ReturnableQuantity, item.Unit);

    public decimal Maximum => item.ReturnableQuantity;

    public int Decimals => item.Unit.AllowsFractions() ? 3 : 0;

    /// <summary>Quanto o cliente pagou pelo item, já com os descontos.</summary>
    public string Paid => BrazilianFormat.Money(item.Total);

    [ObservableProperty]
    public partial decimal? Quantity { get; set; }

    /// <summary>A peça voltou sem condição de venda.</summary>
    [ObservableProperty]
    public partial bool IsDamaged { get; set; }

    /// <summary>Valor devolvido pelo preço efetivamente pago; zero enquanto a quantidade não é válida.</summary>
    public decimal Amount => Quantity is > 0 and { } quantity && quantity <= item.ReturnableQuantity ? item.GetReturnAmount(quantity) : 0;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Description;
}

/// <summary>Devolução de itens de uma venda, no todo ou em parte. Os itens voltam ao estoque; os avariados saem em seguida.</summary>
public sealed partial class ReturnDialogViewModel : EditorDialogViewModel<Sale>
{
    private readonly Sale _sale;
    private readonly ISaleService _sales;

    public ReturnDialogViewModel(Sale sale, ISaleService sales, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(sale);
        _sale = sale;
        _sales = sales;
        foreach (var item in sale.Items.Where(item => item.ReturnableQuantity > 0))
        {
            var line = new ReturnLineViewModel(item);
            line.PropertyChanged += (_, _) =>
            {
                MarkChanged();
                Recalculate();
            };
            Lines.Add(line);
        }

        Recalculate();
        TrackChanges();
    }

    public override string Title => $"Devolução da venda {_sale.NumberText}";

    public override double Width => 860;

    public static IReadOnlyList<string> Reasons { get; } =
        ["Tamanho não serviu", "Defeito", "Desistência", "Troca por outro produto", "Cor diferente da esperada"];

    public ObservableCollection<ReturnLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AmountText { get; private set; } = string.Empty;

    /// <summary>Quanto volta para o cliente, ou que o valor apenas abate o que faltava receber.</summary>
    [ObservableProperty]
    public partial string RefundText { get; private set; } = string.Empty;

    protected override Task<OperationResult<Sale>> SubmitAsync() => _sales.ReturnAsync(
        _sale.Id,
        [.. Lines.Where(line => (line.Quantity ?? 0) != 0).Select(line => new ReturnLine(line.Item.Id, line.Quantity!.Value, line.IsDamaged))],
        Reason);

    private void Recalculate()
    {
        var amount = Lines.Sum(line => line.Amount);
        AmountText = BrazilianFormat.Money(amount);

        // A mesma conta da devolução: só volta dinheiro se o cliente já tinha pago mais do que a venda passa a valer.
        var refund = Math.Max(0, _sale.NetReceived - (_sale.NetTotal - amount));
        RefundText = amount == 0
            ? string.Empty
            : refund > 0
                ? $"Devolva {BrazilianFormat.Money(refund)} ao cliente. O dinheiro é devolvido fora do StockManager."
                : "Nada a devolver em dinheiro: o valor abate o que o cliente ainda devia.";
    }

    /// <summary>Marca tudo o que ainda pode voltar.</summary>
    [RelayCommand]
    private void ReturnAll()
    {
        foreach (var line in Lines)
        {
            line.Quantity = line.Maximum;
        }
    }
}
