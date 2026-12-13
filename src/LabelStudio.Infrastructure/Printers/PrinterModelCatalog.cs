using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Infrastructure.Printers.Generic;

namespace LabelStudio.Infrastructure.Printers;

/// <inheritdoc cref="IPrinterModelCatalog"/>
public sealed class PrinterModelCatalog : IPrinterModelCatalog
{
    private readonly Dictionary<string, IPrinterModel> _modelsById;
    private readonly IPrinterModel _fallback;

    /// <param name="models">Modelos específicos registrados; os genéricos são sempre acrescentados ao final.</param>
    public PrinterModelCatalog(IEnumerable<IPrinterModel> models)
    {
        Models = [.. models, .. GenericPrinterModel.CreateAll()];
        _modelsById = Models.ToDictionary(model => model.Profile.Id, StringComparer.OrdinalIgnoreCase);
        _fallback = _modelsById[GenericPrinterModel.WindowsProfileId];
    }

    public IReadOnlyList<IPrinterModel> Models { get; }

    public IPrinterModel Get(string profileId) =>
        profileId is not null && _modelsById.TryGetValue(profileId, out var model) ? model : _fallback;

    public IPrinterModel? Recognize(string queueName, string driverName)
    {
        var names = new[] { Normalize(driverName), Normalize(queueName) };
        return Models.FirstOrDefault(model =>
            model.Profile.DriverNameHints.Any(hint => names.Any(name => name.Contains(hint, StringComparison.Ordinal))));
    }

    /// <summary>Compara só letras e números: "Elgin L42 Pro Full", "L42PRO-FULL" e "L42 PRO FULL" são o mesmo modelo.</summary>
    private static string Normalize(string? name) =>
        string.Concat((name ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
