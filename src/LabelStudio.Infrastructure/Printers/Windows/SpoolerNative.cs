using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>Identificador de impressora do spooler, fechado automaticamente.</summary>
internal sealed class SafePrinterHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle() => SpoolerNative.ClosePrinter(handle);
}

/// <summary>Funções do spooler do Windows (winspool.drv).</summary>
internal static unsafe partial class SpoolerNative
{
    private const string Library = "winspool.drv";

    public const int ErrorInvalidParameter = 87;
    public const int ErrorInsufficientBuffer = 122;
    public const int ErrorInvalidPrinterName = 1801;
    public const int ErrorInvalidDatatype = 1804;

    public const uint EnumLocal = 0x2;
    public const uint EnumConnections = 0x4;
    public const uint AttributeWorkOffline = 0x400;

    [LibraryImport(Library, EntryPoint = "OpenPrinterW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenPrinter(string name, out SafePrinterHandle printer, nint defaults);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClosePrinter(nint printer);

    [LibraryImport(Library, EntryPoint = "StartDocPrinterW", SetLastError = true)]
    public static partial int StartDocPrinter(SafePrinterHandle printer, int level, in DocInfo info);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EndDocPrinter(SafePrinterHandle printer);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AbortPrinter(SafePrinterHandle printer);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool StartPagePrinter(SafePrinterHandle printer);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EndPagePrinter(SafePrinterHandle printer);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WritePrinter(SafePrinterHandle printer, byte* data, int count, out int written);

    [LibraryImport(Library, EntryPoint = "GetJobW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetJob(SafePrinterHandle printer, int jobId, int level, byte* buffer, int size, out int needed);

    [LibraryImport(Library, EntryPoint = "GetPrinterW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetPrinter(SafePrinterHandle printer, int level, byte* buffer, int size, out int needed);

    [LibraryImport(Library, EntryPoint = "EnumPrintersW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumPrinters(uint flags, nint name, int level, byte* buffer, int size, out int needed, out int count);

    [LibraryImport(Library, EntryPoint = "GetDefaultPrinterW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetDefaultPrinter(char* buffer, ref int size);

    /// <summary>DOC_INFO_1.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DocInfo
    {
        public char* DocumentName;
        public char* OutputFile;
        public char* DataType;
    }

    /// <summary>JOB_INFO_1.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct JobInfo
    {
        public uint JobId;
        public char* PrinterName;
        public char* MachineName;
        public char* UserName;
        public char* Document;
        public char* DataType;
        public char* StatusText;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint TotalPages;
        public uint PagesPrinted;
        public fixed ushort Submitted[8];
    }

    /// <summary>PRINTER_INFO_2.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PrinterInfo
    {
        public char* ServerName;
        public char* PrinterName;
        public char* ShareName;
        public char* PortName;
        public char* DriverName;
        public char* Comment;
        public char* Location;
        public nint DeviceMode;
        public char* SeparatorFile;
        public char* PrintProcessor;
        public char* DataType;
        public char* Parameters;
        public nint SecurityDescriptor;
        public uint Attributes;
        public uint Priority;
        public uint DefaultPriority;
        public uint StartTime;
        public uint UntilTime;
        public uint Status;
        public uint JobCount;
        public uint AveragePagesPerMinute;
    }
}
