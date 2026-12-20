using System.Windows;
using System.Windows.Controls;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Controls;

/// <summary>
/// Escolha de período para filtros, com um rótulo ou outro controle presos à caixa do período. Em "Escolher datas", as duas datas ficam
/// ao lado e descem juntas para a linha de baixo quando não cabem. Cada peça tem a margem dos outros filtros: 8 à direita e 6 embaixo.
/// </summary>
public partial class PeriodPicker : UserControl
{
    public static readonly DependencyProperty FilterProperty =
        DependencyProperty.Register(nameof(Filter), typeof(PeriodFilter), typeof(PeriodPicker));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(PeriodPicker), new PropertyMetadata(string.Empty, (picker, _) => ((PeriodPicker)picker).OnLabelChanged()));

    public static readonly DependencyProperty PrefixProperty =
        DependencyProperty.Register(nameof(Prefix), typeof(object), typeof(PeriodPicker));

    private static readonly DependencyPropertyKey AccessibleNamePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(AccessibleName), typeof(string), typeof(PeriodPicker), new PropertyMetadata("Período"));

    public static readonly DependencyProperty AccessibleNameProperty = AccessibleNamePropertyKey.DependencyProperty;

    public PeriodPicker() => InitializeComponent();

    /// <summary>O período escolhido.</summary>
    public PeriodFilter? Filter
    {
        get => (PeriodFilter?)GetValue(FilterProperty);
        set => SetValue(FilterProperty, value);
    }

    /// <summary>Texto antes da caixa, como "Vencimento:"; vazio, não aparece.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Controle antes da caixa, como a escolha da data a que o período se refere.</summary>
    public object? Prefix
    {
        get => GetValue(PrefixProperty);
        set => SetValue(PrefixProperty, value);
    }

    /// <summary>Nome da caixa para os leitores de tela: o rótulo sem os dois-pontos, ou "Período".</summary>
    public string AccessibleName => (string)GetValue(AccessibleNameProperty);

    private void OnLabelChanged()
    {
        var name = (Label ?? string.Empty).Trim().TrimEnd(':').Trim();
        SetValue(AccessibleNamePropertyKey, name.Length > 0 ? $"Período: {name}" : "Período");
    }
}
