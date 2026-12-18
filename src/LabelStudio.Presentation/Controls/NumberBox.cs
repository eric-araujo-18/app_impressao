using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Presentation.Controls;

/// <summary>
/// Campo numérico com unidade, setas, roda do mouse e digitação livre. O valor acompanha a digitação enquanto ela for
/// válida; ao sair do campo, o texto é corrigido para o limite mais próximo. Em medidas o valor fica sempre em milímetros.
/// </summary>
[TemplatePart(Name = TextPart, Type = typeof(TextBox))]
[TemplatePart(Name = UpPart, Type = typeof(RepeatButton))]
[TemplatePart(Name = DownPart, Type = typeof(RepeatButton))]
public sealed class NumberBox : Control
{
    private const string TextPart = "PART_Text";
    private const string UpPart = "PART_Up";
    private const string DownPart = "PART_Down";

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value),
        typeof(double?),
        typeof(NumberBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((NumberBox)d).OnValueChanged()));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(NumberBox), new PropertyMetadata(0d));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumberBox), new PropertyMetadata(double.MaxValue));

    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
        nameof(Step), typeof(double), typeof(NumberBox), new PropertyMetadata(1d));

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(NumberBox), new PropertyMetadata(2, (d, _) => ((NumberBox)d).UpdateText()));

    public static readonly DependencyProperty SuffixProperty = DependencyProperty.Register(
        nameof(Suffix), typeof(string), typeof(NumberBox), new PropertyMetadata(string.Empty, (d, _) => ((NumberBox)d).UpdateUnit()));

    public static readonly DependencyProperty IsMeasureProperty = DependencyProperty.Register(
        nameof(IsMeasure), typeof(bool), typeof(NumberBox), new PropertyMetadata(false, (d, _) => ((NumberBox)d).UpdateUnit()));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(NumberBox), new PropertyMetadata(string.Empty, (d, _) => ((NumberBox)d).UpdateText()));

    public static readonly DependencyProperty UpdatesWhileTypingProperty = DependencyProperty.Register(
        nameof(UpdatesWhileTyping), typeof(bool), typeof(NumberBox), new PropertyMetadata(true));

    private static readonly DependencyPropertyKey DisplaySuffixKey = DependencyProperty.RegisterReadOnly(
        nameof(DisplaySuffix), typeof(string), typeof(NumberBox), new PropertyMetadata(string.Empty));

    private static readonly DependencyPropertyKey IsEmptyShownKey = DependencyProperty.RegisterReadOnly(
        nameof(IsEmptyShown), typeof(bool), typeof(NumberBox), new PropertyMetadata(false));

    public static readonly DependencyProperty DisplaySuffixProperty = DisplaySuffixKey.DependencyProperty;

    public static readonly DependencyProperty IsEmptyShownProperty = IsEmptyShownKey.DependencyProperty;

    private TextBox? _text;
    private bool _isTyping;
    private bool _isFormatting;

    static NumberBox()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(NumberBox), new FrameworkPropertyMetadata(typeof(NumberBox)));
        Ui.UnitProperty.OverrideMetadata(
            typeof(NumberBox),
            new FrameworkPropertyMetadata(
                LengthUnit.Millimeter,
                FrameworkPropertyMetadataOptions.Inherits,
                (d, _) => ((NumberBox)d).UpdateUnit()));
    }

    /// <summary>Valor atual; nulo quando o campo aceita ficar vazio. Medidas são informadas em milímetros.</summary>
    public double? Value
    {
        get => (double?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Passo das setas.</summary>
    public double Step
    {
        get => (double)GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public int Decimals
    {
        get => (int)GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    /// <summary>Unidade fixa, como "pt". Em medidas é ignorada.</summary>
    public string Suffix
    {
        get => (string)GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    /// <summary>Indica que o valor é uma medida em milímetros, apresentada na unidade escolhida pelo usuário.</summary>
    public bool IsMeasure
    {
        get => (bool)GetValue(IsMeasureProperty);
        set => SetValue(IsMeasureProperty, value);
    }

    /// <summary>Texto mostrado quando não há valor; se preenchido, o campo aceita ficar vazio.</summary>
    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    /// <summary>Falso quando o valor só deve mudar com Enter ou ao sair do campo, como no tamanho da etiqueta.</summary>
    public bool UpdatesWhileTyping
    {
        get => (bool)GetValue(UpdatesWhileTypingProperty);
        set => SetValue(UpdatesWhileTypingProperty, value);
    }

    public string DisplaySuffix => (string)GetValue(DisplaySuffixProperty);

    public bool IsEmptyShown => (bool)GetValue(IsEmptyShownProperty);

    private bool AllowsEmpty => EmptyText.Length > 0;

    private LengthUnit Unit => IsMeasure ? Ui.GetUnit(this) : LengthUnit.Millimeter;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _text = GetTemplateChild(TextPart) as TextBox;
        if (_text is not null)
        {
            _text.TextChanged += OnTextChanged;
            _text.LostKeyboardFocus += (_, _) => Commit();
            _text.GotKeyboardFocus += (_, _) => _text.SelectAll();
            _text.PreviewMouseLeftButtonDown += OnTextMouseDown;
        }

        if (GetTemplateChild(UpPart) is RepeatButton up)
        {
            up.Click += (_, _) => Increment(1);
        }

        if (GetTemplateChild(DownPart) is RepeatButton down)
        {
            down.Click += (_, _) => Increment(-1);
        }

        UpdateUnit();
    }

    /// <summary>Leva o foco ao campo de texto, já selecionado.</summary>
    public void FocusText() => _text?.Focus();

    /// <summary>Aplica o texto digitado, corrigindo-o para os limites.</summary>
    internal void Commit()
    {
        _isTyping = false;
        if (_text is not null)
        {
            if (string.IsNullOrWhiteSpace(_text.Text) && AllowsEmpty)
            {
                SetCurrentValue(ValueProperty, null);
            }
            else if (TryParse(_text.Text, out var value))
            {
                var limited = Limit(value);
                if (Value is not { } current || !IsSameText(current, limited))
                {
                    SetCurrentValue(ValueProperty, limited);
                }
            }
        }

        UpdateText();
    }

    internal void Increment(int direction)
    {
        Commit();
        var unit = GetDisplayStep();
        var current = LengthUnits.FromMillimeters(Value ?? Math.Max(Minimum, 0), Unit);
        var next = Math.Round((current + (direction * unit)) / unit) * unit;
        SetCurrentValue(ValueProperty, (double?)Limit(Math.Round(LengthUnits.ToMillimeters(next, Unit), 4)));
        _text?.SelectAll();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
                Increment((e.Key == Key.Up ? 1 : -1) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1));
                e.Handled = true;
                break;
            case Key.Enter:
                // Não é marcado como tratado: em diálogos, Enter também aciona o botão padrão.
                Commit();
                _text?.SelectAll();
                break;
        }
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (IsKeyboardFocusWithin)
        {
            Increment(Math.Sign(e.Delta));
            e.Handled = true;
        }
    }

    private void OnTextMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_text is { IsKeyboardFocusWithin: false })
        {
            // O primeiro clique seleciona tudo, para que a digitação substitua o valor.
            _text.Focus();
            e.Handled = true;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isFormatting || _text is null)
        {
            return;
        }

        SetValue(IsEmptyShownKey, _text.Text.Length == 0 && AllowsEmpty);
        if (!UpdatesWhileTyping)
        {
            return;
        }

        _isTyping = true;
        if (TryParse(_text.Text, out var value) && value >= Minimum && value <= Maximum)
        {
            SetCurrentValue(ValueProperty, value);
        }
        else if (_text.Text.Length == 0 && AllowsEmpty)
        {
            SetCurrentValue(ValueProperty, null);
        }
    }

    private void OnValueChanged()
    {
        if (!_isTyping)
        {
            UpdateText();
        }
        else if (_text is not null && (!TryParse(_text.Text, out var typed) || Value is not { } current || !IsSameText(typed, current)))
        {
            // O valor mudou por outro motivo (desfazer, por exemplo) enquanto o campo tinha o foco.
            _isTyping = false;
            UpdateText();
        }
    }

    private void UpdateUnit()
    {
        SetValue(DisplaySuffixKey, IsMeasure ? LengthUnits.GetSuffix(Unit) : Suffix);
        UpdateText();
    }

    private void UpdateText()
    {
        if (_text is null)
        {
            return;
        }

        _isFormatting = true;
        var text = Value is { } value ? Format(value) : string.Empty;
        if (_text.Text != text)
        {
            _text.Text = text;
        }

        _isFormatting = false;
        SetValue(IsEmptyShownKey, text.Length == 0 && AllowsEmpty);
    }

    /// <summary>Os limites vêm de outras propriedades e podem, por um instante, estar invertidos; Math.Clamp falharia.</summary>
    private double Limit(double value) => Math.Max(Minimum, Math.Min(value, Maximum));

    private bool IsSameText(double first, double second) => Format(first) == Format(second);

    private string Format(double value)
    {
        var decimals = IsMeasure ? LengthUnits.GetDecimals(Unit) : Decimals;
        return LengthUnits.FromMillimeters(value, Unit).ToString("0." + new string('#', decimals), MeasurementText.Culture);
    }

    private double GetDisplayStep() => Unit switch
    {
        LengthUnit.Centimeter => Step / 10,
        LengthUnit.Inch => 0.02,
        _ => Step,
    };

    private bool TryParse(string text, out double value)
    {
        // Aceita vírgula ou ponto como separador decimal.
        var normalized = text.Trim().Replace(',', '.');
        var isValid = double.TryParse(
            normalized,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out var typed) && double.IsFinite(typed);
        value = isValid ? LengthUnits.ToMillimeters(typed, Unit) : 0;
        return isValid;
    }
}
