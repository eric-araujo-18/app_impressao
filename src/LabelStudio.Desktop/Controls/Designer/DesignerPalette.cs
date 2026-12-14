using System.Windows;
using System.Windows.Media;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Cores da área de desenho, lidas do tema em vigor.</summary>
public sealed record DesignerPalette
{
    public SKColor Workspace { get; private init; }

    public SKColor Liner { get; private init; }

    public SKColor LinerEdge { get; private init; }

    public SKColor Ruler { get; private init; }

    public SKColor RulerText { get; private init; }

    public SKColor Note { get; private init; }

    public SKColor Border { get; private init; }

    public SKColor GridLine { get; private init; }

    public SKColor Accent { get; private init; }

    public SKColor AccentSoft { get; private init; }

    public SKColor Danger { get; private init; }

    public SKColor BadgeSurface { get; private init; }

    public SKColor BadgeText { get; private init; }

    public static DesignerPalette FromTheme(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new DesignerPalette
        {
            Workspace = Read("Brush.Workspace"),
            Liner = Read("Brush.Liner"),
            LinerEdge = Read("Brush.LinerEdge"),
            Ruler = Read("Brush.Ruler"),
            RulerText = Read("Brush.RulerText"),
            Note = Read("Brush.TextMuted"),
            Border = Read("Brush.Border"),
            GridLine = Read("Brush.GridLine"),

            // Sobre o papel, sempre branco, valem tons escuros nos dois temas.
            Accent = new SKColor(0x0B, 0x6E, 0x7A),
            AccentSoft = Read("Brush.AccentSoft"),
            Danger = new SKColor(0xC0, 0x2B, 0x1F),
            BadgeSurface = Read("Brush.ToastSurface"),
            BadgeText = Read("Brush.ToastText"),
        };

        SKColor Read(string key) => element.TryFindResource(key) is SolidColorBrush { Color: var color }
            ? new SKColor(color.R, color.G, color.B, color.A)
            : SKColors.Gray;
    }
}
