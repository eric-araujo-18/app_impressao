using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Infrastructure.Printers.Generic;

/// <summary>Perfis genéricos: funcionam com qualquer impressora que aceite a linguagem, com limites informados pelo usuário.</summary>
public sealed class GenericPrinterModel : IPrinterModel
{
    public const string WindowsProfileId = "windows-generic";

    private readonly byte[]? _calibrationCommand;

    private GenericPrinterModel(PrinterProfile profile, string? calibrationCommand)
    {
        Profile = profile;
        _calibrationCommand = calibrationCommand is null ? null : Encoding.ASCII.GetBytes(calibrationCommand);
    }

    public PrinterProfile Profile { get; }

    public static IReadOnlyList<GenericPrinterModel> CreateAll() =>
    [
        CreateWindows(),
        CreateNative("zpl-generic", "Impressora térmica ZPL", PrinterLanguage.Zpl, new ValueRange(0, 30), "~JC\r\n"),
        CreateNative("epl2-generic", "Impressora térmica EPL2", PrinterLanguage.Epl, new ValueRange(0, 15), "\nxa\n"),
        CreateNative("pplb-generic", "Impressora térmica PPLB", PrinterLanguage.Pplb, new ValueRange(0, 15), "\nxa\n"),
        CreateNative("ppla-generic", "Impressora térmica PPLA", PrinterLanguage.Ppla, new ValueRange(0, 20), calibration: null),
    ];

    public UtilityCommand? GetUtilityCommand(PrinterUtility utility, PrinterLanguage language) =>
        utility == PrinterUtility.CalibrateSensor && _calibrationCommand is not null && language == Profile.PreferredLanguage.Language
            ? new UtilityCommand(
                _calibrationCommand,
                ExpectsReply: false,
                EvidenceLevel.LanguageReference,
                "Comando de calibração enviado. Se a impressora não reagir, calibre pelo painel conforme o manual dela.")
            : null;

    public PrinterStatusReport ParseStatus(ReadOnlySpan<byte> reply) =>
        new(false, false, "Este perfil não interpreta respostas de status.");

    public string GetManualInstructions(PrinterUtility utility) =>
        "Este perfil genérico não possui um comando para isso. Use os botões da impressora, conforme o manual dela.";

    private static GenericPrinterModel CreateWindows() => new(
        new PrinterProfile
        {
            Id = WindowsProfileId,
            DisplayName = "Impressora do Windows",
            Manufacturer = "Genérica",
            Description = "Qualquer impressora instalada, usando o driver dela.",
            Languages = [new(PrinterLanguage.WindowsDriver, EvidenceLevel.VendorDriver, "Imprime pelo driver instalado no Windows.")],
            Resolutions = [],
            AllowsPrintableWidthOverride = true,
        },
        calibrationCommand: null);

    private static GenericPrinterModel CreateNative(
        string id,
        string name,
        PrinterLanguage language,
        ValueRange darkness,
        string? calibration) => new(
            new PrinterProfile
            {
                Id = id,
                DisplayName = name,
                Manufacturer = "Genérica",
                Description = "Informe a largura útil indicada no manual da impressora.",
                Languages =
                [
                    new(language, EvidenceLevel.LanguageReference, "Comandos conforme a referência pública da linguagem. Confirme com a etiqueta de teste."),
                    new(PrinterLanguage.WindowsDriver, EvidenceLevel.VendorDriver, "Imprime pelo driver instalado no Windows."),
                ],
                Resolutions =
                [
                    new(PrintResolution.Dpi203, PrintableWidthMm: null, MaxPrintLengthMm: null),
                    new(PrintResolution.Dpi300, PrintableWidthMm: null, MaxPrintLengthMm: null),
                    new(PrintResolution.FromDpi(600), PrintableWidthMm: null, MaxPrintLengthMm: null),
                ],
                SpeedsIps = [2, 3, 4, 5, 6],
                Darkness = darkness,
                MaxTearOffAdjustMm = 15,
                SupportsSensorSelection = true,
                SupportsMethodSelection = true,
                AllowsPrintableWidthOverride = true,
            },
            calibration);
}
