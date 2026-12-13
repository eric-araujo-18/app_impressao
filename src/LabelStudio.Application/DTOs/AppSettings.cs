using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>Tamanho gravado pelo usuário para reutilizar.</summary>
public sealed record CustomLabelSize(SizeMm Size, int Columns);

/// <summary>Preferências do aplicativo. São gravadas automaticamente a cada alteração.</summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>Unidade exibida nos campos de medida; o armazenamento é sempre em milímetros.</summary>
    public LengthUnit Unit { get; init; } = LengthUnit.Millimeter;

    public SizeMm DefaultLabelSize { get; init; } = new(50, 30);

    public double DefaultMarginMm { get; init; } = 1.5;

    public double DefaultSpacingMm { get; init; } = 2;

    /// <summary>Nome da loja preenchido nas etiquetas novas.</summary>
    public string DefaultStoreName { get; init; } = string.Empty;

    public string DefaultFontFamily { get; init; } = LabelElement.DefaultFontFamily;

    /// <summary>Mostra a visualização de impressão antes de cada envio.</summary>
    public bool ReviewBeforePrinting { get; init; } = true;

    /// <summary>Aproxima os elementos arrastados de margens e alinhamentos.</summary>
    public bool SnapToGuides { get; init; } = true;

    /// <summary>Mostra a grade milimetrada no editor.</summary>
    public bool ShowGrid { get; init; }

    /// <summary>Reabre a última etiqueta em edição ao iniciar.</summary>
    public bool RestoreDraft { get; init; } = true;

    public IReadOnlyList<CustomLabelSize> CustomSizes { get; init; } = [];
}
