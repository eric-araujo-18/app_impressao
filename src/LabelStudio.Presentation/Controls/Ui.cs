using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Presentation.Controls;

/// <summary>Propriedades anexadas usadas pelos estilos dos controles.</summary>
public static class Ui
{
    /// <summary>Caractere da fonte de ícones do Windows mostrado junto ao conteúdo.</summary>
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
        "Glyph", typeof(string), typeof(Ui), new FrameworkPropertyMetadata(string.Empty));

    public static readonly DependencyProperty GlyphSizeProperty = DependencyProperty.RegisterAttached(
        "GlyphSize", typeof(double), typeof(Ui), new FrameworkPropertyMetadata(15d));

    /// <summary>Dica exibida enquanto o campo está vazio.</summary>
    public static readonly DependencyProperty WatermarkProperty = DependencyProperty.RegisterAttached(
        "Watermark", typeof(string), typeof(Ui), new FrameworkPropertyMetadata(string.Empty));

    public static readonly DependencyProperty HasClearButtonProperty = DependencyProperty.RegisterAttached(
        "HasClearButton", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, OnHasClearButtonChanged));

    private static readonly DependencyPropertyKey HasTextKey = DependencyProperty.RegisterAttachedReadOnly(
        "HasText", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty HasTextProperty = HasTextKey.DependencyProperty;

    /// <summary>Destaca o campo cujo valor precisa de correção.</summary>
    public static readonly DependencyProperty HasProblemProperty = DependencyProperty.RegisterAttached(
        "HasProblem", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false));

    /// <summary>Unidade de medida em vigor; definida na janela e herdada por todos os campos de medida.</summary>
    public static readonly DependencyProperty UnitProperty = DependencyProperty.RegisterAttached(
        "Unit",
        typeof(LengthUnit),
        typeof(Ui),
        new FrameworkPropertyMetadata(LengthUnit.Millimeter, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Coloca o foco no elemento quando ele aparece, para que o usuário já possa digitar ou confirmar.</summary>
    public static readonly DependencyProperty FocusOnLoadProperty = DependencyProperty.RegisterAttached(
        "FocusOnLoad", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, OnFocusOnLoadChanged));

    /// <summary>Verdadeiro nos itens de uma lista aberta, que podem mostrar mais detalhes do que a caixa fechada.</summary>
    public static readonly DependencyProperty IsInDropDownProperty = DependencyProperty.RegisterAttached(
        "IsInDropDown", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Faz o botão abrir, com um clique comum, o menu definido em ContextMenu.</summary>
    public static readonly DependencyProperty OpensMenuProperty = DependencyProperty.RegisterAttached(
        "OpensMenu", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, OnOpensMenuChanged));

    /// <summary>
    /// Nas tabelas, as colunas de largura fixa não encolhem quando falta espaço: um valor como "R$ 1.234,56" cortado no meio engana. Sem
    /// espaço, a tabela rola para o lado.
    /// </summary>
    public static readonly DependencyProperty KeepsColumnWidthsProperty = DependencyProperty.RegisterAttached(
        "KeepsColumnWidths", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, OnKeepsColumnWidthsChanged));

    public static RoutedCommand ClearTextCommand { get; } = new(nameof(ClearTextCommand), typeof(Ui));

    static Ui()
    {
        CommandManager.RegisterClassCommandBinding(
            typeof(TextBox),
            new CommandBinding(ClearTextCommand, (sender, _) =>
            {
                var box = (TextBox)sender;
                box.Clear();
                box.Focus();
            }));
        EventManager.RegisterClassHandler(
            typeof(ComboBox), Selector.SelectionChangedEvent, new SelectionChangedEventHandler(RestoreSelection));
    }

    public static string GetGlyph(DependencyObject element) => (string)element.GetValue(GlyphProperty);

    public static void SetGlyph(DependencyObject element, string value) => element.SetValue(GlyphProperty, value);

    public static double GetGlyphSize(DependencyObject element) => (double)element.GetValue(GlyphSizeProperty);

    public static void SetGlyphSize(DependencyObject element, double value) => element.SetValue(GlyphSizeProperty, value);

    public static string GetWatermark(DependencyObject element) => (string)element.GetValue(WatermarkProperty);

    public static void SetWatermark(DependencyObject element, string value) => element.SetValue(WatermarkProperty, value);

    public static bool GetHasClearButton(DependencyObject element) => (bool)element.GetValue(HasClearButtonProperty);

    public static void SetHasClearButton(DependencyObject element, bool value) => element.SetValue(HasClearButtonProperty, value);

    public static bool GetHasText(DependencyObject element) => (bool)element.GetValue(HasTextProperty);

    public static bool GetHasProblem(DependencyObject element) => (bool)element.GetValue(HasProblemProperty);

    public static void SetHasProblem(DependencyObject element, bool value) => element.SetValue(HasProblemProperty, value);

    public static LengthUnit GetUnit(DependencyObject element) => (LengthUnit)element.GetValue(UnitProperty);

    public static void SetUnit(DependencyObject element, LengthUnit value) => element.SetValue(UnitProperty, value);

    public static bool GetFocusOnLoad(DependencyObject element) => (bool)element.GetValue(FocusOnLoadProperty);

    public static void SetFocusOnLoad(DependencyObject element, bool value) => element.SetValue(FocusOnLoadProperty, value);

    public static bool GetIsInDropDown(DependencyObject element) => (bool)element.GetValue(IsInDropDownProperty);

    public static void SetIsInDropDown(DependencyObject element, bool value) => element.SetValue(IsInDropDownProperty, value);

    public static bool GetKeepsColumnWidths(DependencyObject element) => (bool)element.GetValue(KeepsColumnWidthsProperty);

    public static void SetKeepsColumnWidths(DependencyObject element, bool value) => element.SetValue(KeepsColumnWidthsProperty, value);

    public static bool GetOpensMenu(DependencyObject element) => (bool)element.GetValue(OpensMenuProperty);

    public static void SetOpensMenu(DependencyObject element, bool value) => element.SetValue(OpensMenuProperty, value);

    /// <summary>Leva o foco ao campo e seleciona o texto, para que a digitação o substitua.</summary>
    internal static void FocusAndSelect(TextBox box)
    {
        box.Focus();
        box.SelectAll();
    }

    /// <summary>
    /// Quando a lista de opções é substituída, o WPF relê o item escolhido no meio da troca e a caixa fica em branco, embora o
    /// item esteja na lista nova. Escolhê-lo pela posição restabelece a seleção.
    /// </summary>
    private static void RestoreSelection(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedIndex: < 0, SelectedItem: { } item } box
            && ReferenceEquals(e.OriginalSource, box)
            && box.Items.IndexOf(item) is >= 0 and var index)
        {
            box.SetCurrentValue(Selector.SelectedIndexProperty, index);
        }
    }

    private static void OnKeepsColumnWidthsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not DataGrid grid || !(bool)e.NewValue)
        {
            return;
        }

        // As colunas chegam depois do estilo; na primeira medida elas já estão todas lá, inclusive as escondidas.
        grid.Loaded += (_, _) => KeepColumnWidths(grid);
        grid.Columns.CollectionChanged += (_, _) => KeepColumnWidths(grid);
    }

    private static void KeepColumnWidths(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            if (column.Width.IsAbsolute && column.MinWidth < column.Width.Value)
            {
                column.MinWidth = column.Width.Value;
            }
        }
    }

    private static void OnOpensMenuChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Button button || !(bool)e.NewValue)
        {
            return;
        }

        // Com o menu aberto, pressionar o botão fecha o menu, e o clique que vem em seguida o abriria de novo.
        var isShown = false;
        var ignoresClick = false;
        button.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => ignoresClick = isShown), handledEventsToo: true);
        button.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => ignoresClick = false), handledEventsToo: true);
        button.Click += (_, _) =>
        {
            if (ignoresClick || button.ContextMenu is not { } menu)
            {
                return;
            }

            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.Closed += OnClosed;
            isShown = true;
            menu.IsOpen = true;

            void OnClosed(object sender, RoutedEventArgs args)
            {
                menu.Closed -= OnClosed;
                isShown = false;
            }
        };
    }

    private static void OnHasClearButtonChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox box)
        {
            return;
        }

        box.TextChanged -= OnTextChanged;
        if ((bool)e.NewValue)
        {
            box.TextChanged += OnTextChanged;
            box.SetValue(HasTextKey, box.Text.Length > 0);
        }
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e) =>
        ((TextBox)sender).SetValue(HasTextKey, ((TextBox)sender).Text.Length > 0);

    private static void OnFocusOnLoadChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement target || !(bool)e.NewValue)
        {
            return;
        }

        target.Loaded += (_, _) => TakeFocus();

        // Um botão pode aparecer desativado enquanto algo é preparado; ele recebe o foco quando fica disponível, a não ser que
        // o usuário já esteja digitando em um campo.
        target.IsEnabledChanged += (_, args) =>
        {
            if ((bool)args.NewValue && target.IsLoaded && Keyboard.FocusedElement is not TextBoxBase)
            {
                TakeFocus();
            }
        };

        void TakeFocus()
        {
            target.Focus();
            (target as TextBox)?.SelectAll();
        }
    }
}
