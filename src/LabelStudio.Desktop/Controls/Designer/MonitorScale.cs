using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Tamanho físico dos pontos do monitor, para que o zoom de 100% mostre a etiqueta em tamanho real.</summary>
internal static partial class MonitorScale
{
    private const double MillimetersPerInch = 25.4;
    private const double DefaultDipsPerMillimeter = 96 / MillimetersPerInch;
    private const int HorizontalSize = 4;
    private const int HorizontalResolution = 8;
    private const uint NearestMonitor = 2;

    /// <summary>
    /// Unidades do WPF por milímetro no monitor em que o elemento está. Monitores informam o próprio tamanho; quando o valor
    /// é ausente ou absurdo (projetores, por exemplo), vale a convenção de 96 por polegada.
    /// </summary>
    public static double GetDipsPerMillimeter(Visual visual)
    {
        if (PresentationSource.FromVisual(visual) is not HwndSource { Handle: not 0 } source)
        {
            return DefaultDipsPerMillimeter;
        }

        var pixelsPerMillimeter = GetPixelsPerMillimeter(source.Handle);
        var pixelsPerInch = pixelsPerMillimeter * MillimetersPerInch;
        return pixelsPerInch is >= 60 and <= 600
            ? pixelsPerMillimeter / VisualTreeHelper.GetDpi(visual).DpiScaleX
            : DefaultDipsPerMillimeter;
    }

    private static double GetPixelsPerMillimeter(nint window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, NearestMonitor), ref info))
        {
            return 0;
        }

        var context = CreateDC(info.DeviceName, null, null, 0);
        if (context == 0)
        {
            return 0;
        }

        try
        {
            var millimeters = GetDeviceCaps(context, HorizontalSize);
            return millimeters > 0 ? GetDeviceCaps(context, HorizontalResolution) / (double)millimeters : 0;
        }
        finally
        {
            _ = DeleteDC(context);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    // Estrutura com texto de tamanho fixo: o gerador de LibraryImport não a suporta.
#pragma warning disable SYSLIB1054
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
#pragma warning restore SYSLIB1054

    [LibraryImport("gdi32.dll", EntryPoint = "CreateDCW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDC(string? driver, string? device, string? output, nint settings);

    [LibraryImport("gdi32.dll")]
    private static partial int GetDeviceCaps(nint context, int index);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint context);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Int32Rect Monitor;
        public Int32Rect WorkArea;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }
}
