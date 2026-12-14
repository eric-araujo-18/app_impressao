using System.ComponentModel;
using System.Runtime.InteropServices;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>Área de trabalho do Windows criada só para os testes, que nunca é exibida.</summary>
internal static partial class HiddenDesktop
{
    private const uint AllAccess = 0x10000000;
    private const uint ApartmentThreaded = 2;

    /// <summary>Faz com que as janelas criadas por esta linha nasçam na área oculta.</summary>
    /// <remarks>
    /// A área existe enquanto houver uma linha nela, portanto não é preciso fechá-la: termina junto com o processo.
    /// </remarks>
    public static void Enter()
    {
        var desktop = CreateDesktopW($"LabelStudio.Testes.{Environment.ProcessId}", null, 0, 0, AllAccess, 0);
        if (desktop == 0)
        {
            throw Failure("criar");
        }

        // O COM mantém uma janela interna em linhas STA, como a da interface, e ela impediria a troca. Encerrar e iniciar o
        // COM de novo recria essa janela já na área oculta.
        CoUninitialize();
        var isInside = SetThreadDesktop(desktop);
        var failure = isInside ? null : Failure("entrar na");
        Marshal.ThrowExceptionForHR(CoInitializeEx(0, ApartmentThreaded));
        if (failure is not null)
        {
            throw failure;
        }
    }

    private static Win32Exception Failure(string action)
    {
        var error = Marshal.GetLastPInvokeError();
        return new(error, $"Falha ao {action} área de trabalho oculta dos testes (erro {error}: {Marshal.GetPInvokeErrorMessage(error)}).");
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktopW(string name, string? device, nint deviceMode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadDesktop(nint desktop);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint mode);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
