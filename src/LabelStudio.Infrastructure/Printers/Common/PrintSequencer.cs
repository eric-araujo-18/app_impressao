using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Common;

/// <summary>Formulário e quantas vezes ele é impresso em sequência.</summary>
internal readonly record struct PrintRun(ScenePage Page, int Quantity);

/// <summary>Define a ordem física de impressão e deixa a própria impressora repetir formulários iguais.</summary>
internal static class PrintSequencer
{
    /// <summary>
    /// As cópias de uma composição saem juntas: com três cópias das composições 1 e 2, a ordem é 1, 1, 1, 2, 2, 2. Quando a
    /// composição tem formulários diferentes empilhados, ela é repetida inteira, para manter a sequência montada na tela.
    /// </summary>
    public static IEnumerable<PrintRun> GetRuns(PrintPlan plan)
    {
        var copies = plan.Settings.Copies;
        var isRepeated = plan.Document.Composition.ContentMode == ContentMode.Repeat;
        foreach (var composition in plan.Scene.Pages.GroupBy(page => page.CompositionIndex))
        {
            var pages = composition.ToList();
            if (pages.Count == 1 || isRepeated)
            {
                yield return new PrintRun(pages[0], copies * pages.Count);
                continue;
            }

            for (var copy = 0; copy < copies; copy++)
            {
                foreach (var page in pages)
                {
                    yield return new PrintRun(page, 1);
                }
            }
        }
    }
}
