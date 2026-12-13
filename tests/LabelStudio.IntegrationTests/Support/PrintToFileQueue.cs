using LabelStudio.Infrastructure.Printers.Windows;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>
/// Fila virtual do Windows usada para exercitar o spooler e o driver sem papel: a saída é sempre desviada para um arquivo.
/// As demais impressoras instaladas no computador nunca são usadas pelos testes.
/// </summary>
internal static class PrintToFileQueue
{
    public const string Name = "Microsoft Print to PDF";

    public static void SkipIfMissing() => Assert.SkipUnless(
        PrintSpooler.GetQueues().Any(queue => queue.Name == Name),
        $"A impressora virtual \"{Name}\" não está instalada neste Windows.");
}
