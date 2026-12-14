namespace LabelStudio.Application.Printing;

/// <summary>Guia rápido de um modelo, escrito para quem opera a impressora.</summary>
/// <param name="Sections">Assuntos, na ordem em que devem ser lidos.</param>
/// <param name="Source">Origem das informações.</param>
public sealed record PrinterGuide(IReadOnlyList<PrinterGuideSection> Sections, string Source);

public sealed record PrinterGuideSection(string Title, IReadOnlyList<PrinterGuideItem> Items)
{
    public override string ToString() => Title;
}

/// <param name="Title">O que o usuário vê ou faz.</param>
/// <param name="Description">O que significa ou o que acontece.</param>
public sealed record PrinterGuideItem(string Title, string Description)
{
    public override string ToString() => $"{Title}: {Description}";
}
