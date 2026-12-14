using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Services;

/// <summary>
/// Impressora em uso, compartilhada por todas as telas. Escolher outra a torna padrão, portanto a escolha é lembrada na
/// próxima abertura.
/// </summary>
public sealed class PrinterSelection : ObservableObject
{
    private readonly IPrinterConfigurationService _configurations;
    private readonly IPrinterModelCatalog _catalog;
    private readonly IPrinterService _printerService;
    private readonly ErrorReporter _errors;
    private PrinterConfiguration? _current;
    private bool _isRefreshing;

    public PrinterSelection(
        IPrinterConfigurationService configurations,
        IPrinterModelCatalog catalog,
        IPrinterService printerService,
        ErrorReporter errors)
    {
        _configurations = configurations;
        _catalog = catalog;
        _printerService = printerService;
        _errors = errors;
        configurations.Changed += async (_, _) => await TryAsync(RefreshAsync);
    }

    /// <summary>Disparado quando a impressora em uso ou a configuração dela muda.</summary>
    public event EventHandler? Changed;

    public ObservableCollection<PrinterConfiguration> Printers { get; } = [];

    public PrinterConfiguration? Current
    {
        get => _current;
        set
        {
            // Ao recriar a lista, a caixa de seleção informa nulo por um instante.
            if (_isRefreshing || value is null || ReferenceEquals(value, _current))
            {
                return;
            }

            SetCurrent(value);
            _ = TryAsync(() => _configurations.SetDefaultAsync(value.Id));
        }
    }

    public PrinterProfile? Profile => _current is null ? null : _catalog.Get(_current.ProfileId).Profile;

    public PrintResolution Resolution => _current is null ? PrintResolution.Dpi203 : _printerService.GetResolution(_current);

    /// <summary>Largura útil da impressora em uso; nulo quando desconhecida.</summary>
    public double? PrintableWidthMm =>
        _current is not null && Profile is { } profile ? PrintCompatibilityValidator.GetPrintableWidthMm(profile, _current) : null;

    public async Task RefreshAsync()
    {
        var printers = await _configurations.GetAllAsync();
        _isRefreshing = true;
        Printers.Clear();
        foreach (var printer in printers)
        {
            Printers.Add(printer);
        }

        _isRefreshing = false;
        SetCurrent(printers.FirstOrDefault(printer => printer.IsDefault) ?? (printers.Count > 0 ? printers[0] : null));
    }

    private void SetCurrent(PrinterConfiguration? printer)
    {
        _current = printer;
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(Profile));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao atualizar a impressora em uso.");
        }
    }
}
