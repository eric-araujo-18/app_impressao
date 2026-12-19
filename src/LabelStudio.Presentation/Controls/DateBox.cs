using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using LabelStudio.Domain.Services;

namespace LabelStudio.Presentation.Controls;

/// <summary>Campo de data com calendário. Aceita a digitação com ou sem as barras: 14/12/2026, 14122026 ou 14/12.</summary>
public sealed class DateBox : DatePicker
{
    public static readonly DependencyProperty DateProperty = DependencyProperty.Register(
        nameof(Date),
        typeof(DateOnly?),
        typeof(DateBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDateChanged));

    private static readonly string[] Formats =
        ["d/M/yyyy", "d/M/yy", "ddMMyyyy", "ddMMyy", "d-M-yyyy", "d.M.yyyy", "yyyy-M-d", "d/M", "ddMM"];

    /// <summary>Dia escolhido; nulo com o campo em branco.</summary>
    public DateOnly? Date
    {
        get => (DateOnly?)GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    /// <summary>Lê uma data digitada; sem o ano, vale o atual.</summary>
    public static bool TryParse(string? text, out DateOnly date) =>
        DateOnly.TryParseExact((text ?? string.Empty).Trim(), Formats, MeasurementText.Culture, DateTimeStyles.None, out date)
        && date.Year is >= 1900 and <= 2200;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // O controle do WPF põe "Mostrar Calendário" como texto do botão, que tem só o ícone: o texto aparecia cortado ao lado da data.
        // O nome para os leitores de tela já vem do modelo.
        if (GetTemplateChild("PART_Button") is Button button)
        {
            button.Content = null;
        }

        if (GetTemplateChild("PART_TextBox") is DatePickerTextBox box)
        {
            // Quem recebe o foco é o campo de dentro: é ele que precisa dizer o nome aos leitores de tela.
            box.SetBinding(
                AutomationProperties.NameProperty,
                new System.Windows.Data.Binding { Source = this, Path = new PropertyPath(AutomationProperties.NameProperty) });
        }
    }

    protected override void OnSelectedDateChanged(SelectionChangedEventArgs e)
    {
        base.OnSelectedDateChanged(e);
        SetCurrentValue(DateProperty, SelectedDate is { } date ? DateOnly.FromDateTime(date) : (DateOnly?)null);
    }

    /// <summary>O controle do WPF só entende a data com separadores; aqui entram os demais formatos.</summary>
    protected override void OnDateValidationError(DatePickerDateValidationErrorEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (TryParse(e.Text, out var date))
        {
            SetCurrentValue(DateProperty, (DateOnly?)date);
        }

        base.OnDateValidationError(e);
    }

    private static void OnDateChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        var date = ((DateOnly?)e.NewValue)?.ToDateTime(TimeOnly.MinValue);
        var box = (DateBox)element;
        if (box.SelectedDate != date)
        {
            box.SetCurrentValue(SelectedDateProperty, date);
        }
    }
}
