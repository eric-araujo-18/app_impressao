namespace LabelStudio.Domain.Entities;

/// <summary>Produto do cadastro opcional, reutilizável nas etiquetas.</summary>
public sealed class Product
{
    public const int NameMaxLength = 120;
    public const int CodeMaxLength = 60;
    public const int SizeMaxLength = 30;
    public const int ColorMaxLength = 40;
    public const int BarcodeMaxLength = 80;
    public const decimal MaxPrice = 9_999_999.99m;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    /// <summary>Preço de venda; nulo quando não informado.</summary>
    public decimal? Price { get; set; }

    public string Size { get; set; } = string.Empty;

    public string Color { get; set; } = string.Empty;

    public string Barcode { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Remove espaços das pontas e troca quebras de linha e tabulações coladas por espaço.</summary>
    public void Normalize()
    {
        Name = CleanText(Name);
        Code = CleanText(Code);
        Size = CleanText(Size);
        Color = CleanText(Color);
        Barcode = CleanText(Barcode);
    }

    public Product Clone() => (Product)MemberwiseClone();

    public override string ToString() => Name;

    private static string CleanText(string? value) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : string.Concat(value.Select(character => char.IsControl(character) ? ' ' : character)).Trim();
}
