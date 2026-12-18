using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace LabelStudio.Presentation.Converters;

/// <summary>Marca a opção cujo parâmetro é igual ao valor; ao ser marcada, devolve o parâmetro. Usado com RadioButton.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, Coerce(parameter, value));

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Coerce(parameter, targetType) ?? Binding.DoNothing : Binding.DoNothing;

    private static object? Coerce(object? parameter, object? reference) =>
        reference is null ? parameter : Coerce(parameter, reference.GetType());

    private static object? Coerce(object? parameter, Type type)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        if (parameter is null || target.IsInstanceOfType(parameter) || target == typeof(object))
        {
            return parameter;
        }

        return target.IsEnum && parameter is string name
            ? Enum.Parse(target, name)
            : System.Convert.ChangeType(parameter, target, CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Visível quando o valor é "verdadeiro": booleano verdadeiro, texto não vazio, número diferente de zero ou objeto presente.
/// Com o parâmetro "not" o resultado é invertido; com "hidden", o espaço é mantido.
/// </summary>
public sealed class VisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var options = parameter as string ?? string.Empty;
        var isVisible = IsTruthy(value) != options.Contains("not", StringComparison.Ordinal);
        return isVisible
            ? Visibility.Visible
            : options.Contains("hidden", StringComparison.Ordinal) ? Visibility.Hidden : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private static bool IsTruthy(object? value) => value switch
    {
        null => false,
        bool flag => flag,
        string text => text.Length > 0,
        int number => number != 0,
        _ => true,
    };
}

/// <summary>Visível quando o valor é igual ao parâmetro.</summary>
public sealed class EqualsVisibilityConverter : IValueConverter
{
    private static readonly EqualsConverter Comparer = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Comparer.Convert(value, typeof(bool), parameter, culture) is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Datas gravadas em UTC, apresentadas no horário do computador.</summary>
public sealed class LocalDateConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is DateTime date
        ? DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime().ToString(parameter as string ?? "dd/MM/yyyy HH:mm", Domain.Services.MeasurementText.Culture)
        : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
