using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>Contexto de dispositivo de impressora, liberado automaticamente.</summary>
internal sealed class SafeDeviceContext() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle() => GdiNative.DeleteDC(handle);
}

/// <summary>Funções GDI usadas para imprimir pelo driver com controle exato dos pontos.</summary>
internal static unsafe partial class GdiNative
{
    private const string Library = "gdi32.dll";

    public const int ErrorCancelled = 1223;
    public const uint SourceCopy = 0x00CC0020;
    public const int ColorOnColor = 3;

    /// <summary>Índices de GetDeviceCaps.</summary>
    public enum DeviceCapability
    {
        HorizontalResolution = 8,
        VerticalResolution = 10,
        DpiX = 88,
        DpiY = 90,
        PhysicalWidth = 110,
        PhysicalHeight = 111,
        PhysicalOffsetX = 112,
        PhysicalOffsetY = 113,
    }

    [LibraryImport(Library, EntryPoint = "CreateDCW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeDeviceContext CreateDC(string? driver, string device, string? port, nint deviceMode);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint context);

    [LibraryImport(Library)]
    public static partial int GetDeviceCaps(SafeDeviceContext context, DeviceCapability index);

    [LibraryImport(Library, EntryPoint = "StartDocW", SetLastError = true)]
    public static partial int StartDoc(SafeDeviceContext context, in DocumentInfo info);

    [LibraryImport(Library, SetLastError = true)]
    public static partial int EndDoc(SafeDeviceContext context);

    [LibraryImport(Library, SetLastError = true)]
    public static partial int AbortDoc(SafeDeviceContext context);

    [LibraryImport(Library, SetLastError = true)]
    public static partial int StartPage(SafeDeviceContext context);

    [LibraryImport(Library, SetLastError = true)]
    public static partial int EndPage(SafeDeviceContext context);

    [LibraryImport(Library)]
    public static partial int SetStretchBltMode(SafeDeviceContext context, int mode);

    [LibraryImport(Library, SetLastError = true)]
    public static partial int StretchDIBits(
        SafeDeviceContext context,
        int targetX,
        int targetY,
        int targetWidth,
        int targetHeight,
        int sourceX,
        int sourceY,
        int sourceWidth,
        int sourceHeight,
        byte* bits,
        in BitmapInfo info,
        uint usage,
        uint operation);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint GlobalFree(nint memory);

    /// <summary>DOCINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DocumentInfo
    {
        public int Size;
        public char* DocumentName;
        public char* OutputFile;
        public char* DataType;
        public uint Type;
    }

    /// <summary>BITMAPINFO de 1 bit: cabeçalho e paleta com branco e preto.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public int HeaderSize;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint ImageSize;
        public int PixelsPerMeterX;
        public int PixelsPerMeterY;
        public uint UsedColors;
        public uint ImportantColors;
        public uint WhiteColor;
        public uint BlackColor;
    }
}
