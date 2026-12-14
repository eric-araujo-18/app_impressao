using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Desktop.Controls;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Modelo apresentado como cartão, com miniatura.</summary>
public sealed partial class TemplateCard(LabelTemplate template, LengthUnit unit) : ObservableObject
{
    public LabelTemplate Template => template;

    public string Name => template.Name;

    public string Description => template.Description;

    public string Summary
    {
        get
        {
            var size = LengthUnits.FormatSize(template.LabelWidthMm, template.LabelHeightMm, unit);
            return template.LabelsPerComposition == 1 ? size : $"{size} · {template.LabelsPerComposition} por vez";
        }
    }

    [ObservableProperty]
    public partial ImageSource? Thumbnail { get; set; }
}
