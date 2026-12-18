using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LabelStudio.Domain.Services;

namespace LabelStudio.Presentation.Controls;

/// <summary>
/// Campo para dinheiro e quantidades, com precisão decimal exata. O valor acompanha a digitação enquanto ela for válida; ao sair do campo,
/// o texto volta a mostrar o valor em vigor, de modo que o que está na tela é sempre o que será gravado.
/// </summary>
public sealed class DecimalBox : TextBox
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value),
        typeof(decimal?),
        typeof(DecimalBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((DecimalBox)d).OnValueChanged()));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(decimal), typeof(DecimalBox), new PropertyMetadata(9_999_999.999m));

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(DecimalBox), new PropertyMetadata(2, (d, _) => ((DecimalBox)d).ShowValue()));

    public static readonly DependencyProperty IsMoneyProperty = DependencyProperty.Register(
        nameof(IsMoney), typeof(bool), typeof(DecimalBox), new PropertyMetadata(false, (d, _) => ((DecimalBox)d).ShowValue()));

    private bool _isTyping;
    private bool _isShowing;

    /// <summary>Valor em vigor; nulo com o campo em branco.</summary>
    public decimal? Value
    {
        get => (decimal?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public decimal Maximum
    {
        get => (decimal)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Casas decimais aceitas; zero só aceita inteiros.</summary>
    public int Decimals
    {
        get => (int)GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    /// <summary>Mostra sempre os centavos, como "59,90".</summary>
    public bool IsMoney
    {
        get => (bool)GetValue(IsMoneyProperty);
        set => SetValue(IsMoneyProperty, value);
    }

    /// <summary>Lê um número digitado no padrão brasileiro, com ou sem milhares; um ponto sozinho antes das casas decimais também serve.</summary>
    public static bool TryParse(string? text, out decimal value)
    {
        var typed = (text ?? string.Empty).Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        var dot = typed.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0 && dot == typed.LastIndexOf('.') && !typed.Contains(',', StringComparison.Ordinal) && typed.Length - dot - 1 != 3)
        {
            typed = typed.Replace('.', ',');
        }

        return decimal.TryParse(typed, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, MeasurementText.Culture, out value);
    }

    /// <summary>Encerra a digitação: o que não pôde ser lido dá lugar ao último valor válido.</summary>
    internal void Commit()
    {
        _isTyping = false;
        ShowValue();
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        if (_isShowing)
        {
            return;
        }

        _isTyping = true;
        if (string.IsNullOrWhiteSpace(Text))
        {
            SetCurrentValue(ValueProperty, null);
        }
        else if (TryParse(Text, out var typed) && typed <= Maximum)
        {
            SetCurrentValue(ValueProperty, (decimal?)decimal.Round(typed, Decimals, MidpointRounding.AwayFromZero));
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        SelectAll();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);

        // O menu de contexto também tira o foco do teclado, e a digitação continua depois dele.
        if (e.NewFocus is not System.Windows.Controls.ContextMenu)
        {
            Commit();
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (!IsKeyboardFocusWithin)
        {
            // O primeiro clique seleciona tudo, para que a digitação substitua o valor.
            Focus();
            e.Handled = true;
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Enter)
        {
            // Não é marcado como tratado: em diálogos, Enter também aciona o botão padrão.
            Commit();
            SelectAll();
        }
    }

    private void OnValueChanged()
    {
        if (!_isTyping)
        {
            ShowValue();
        }
        else if (!(string.IsNullOrWhiteSpace(Text) ? Value is null : TryParse(Text, out var typed) && Round(typed) == Value))
        {
            // O valor mudou por outro motivo enquanto o campo tinha o foco.
            Commit();
        }
    }

    private decimal Round(decimal value) => decimal.Round(value, Decimals, MidpointRounding.AwayFromZero);

    private void ShowValue()
    {
        if (_isTyping)
        {
            return;
        }

        var format = IsMoney ? "N2" : "#,0." + new string('#', Decimals);
        var text = Value?.ToString(format, MeasurementText.Culture) ?? string.Empty;
        if (Text == text)
        {
            return;
        }

        _isShowing = true;
        SetCurrentValue(TextProperty, text);
        _isShowing = false;
    }
}
