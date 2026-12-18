using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Item vendável do cadastro: o que vai na etiqueta, no estoque e na venda. Em um produto com grade é uma das variações; nos demais, é o
/// próprio produto. Os dados comuns às variações ficam em <see cref="ProductFamily"/>.
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 120;
    public const int CodeMaxLength = 60;
    public const int SizeMaxLength = 30;
    public const int ColorMaxLength = 40;
    public const int BarcodeMaxLength = 80;
    public const decimal MaxPrice = 9_999_999.99m;

    public int Id { get; set; }

    /// <summary>Identificador permanente, usado entre os aplicativos e em exportações.</summary>
    public Guid PublicId { get; set; } = Guid.NewGuid();

    public int FamilyId { get; set; }

    public ProductFamily? Family { get; set; }

    /// <summary>Nome do produto, repetido aqui para que a etiqueta e a pesquisa não dependam de outra tabela.</summary>
    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    /// <summary>Preço de venda; nulo quando não informado.</summary>
    public decimal? Price { get; set; }

    /// <summary>Preço durante a promoção, cujas datas estão em <see cref="Family"/>.</summary>
    public decimal? PromotionalPrice { get; set; }

    /// <summary>Verdadeiro quando o preço desta variação não acompanha o do produto.</summary>
    public bool HasOwnPrice { get; set; }

    public decimal? Cost { get; set; }

    public bool HasOwnCost { get; set; }

    public string Size { get; set; } = string.Empty;

    public string Color { get; set; } = string.Empty;

    public string Barcode { get; set; } = string.Empty;

    /// <summary>Saldo atual. Só muda junto com uma movimentação: alterar esta propriedade e gravar o produto não tem efeito.</summary>
    public decimal Stock { get; set; }

    /// <summary>Quantidade a partir da qual o estoque é considerado baixo; zero desliga o aviso.</summary>
    public decimal MinimumStock { get; set; }

    public bool HasOwnMinimumStock { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Código ou código de barras repetido, gravado antes de eles passarem a ser exclusivos. Fica como está até ser corrigido, porque
    /// trocá-lo sozinho invalidaria etiquetas já coladas.
    /// </summary>
    public bool HasRepeatedCodes { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public string Brand => Family?.Brand ?? string.Empty;

    /// <summary>Tamanho e cor, como "M · Preta"; vazio em produtos sem grade.</summary>
    public string VariationName => string.Join(" · ", new[] { Size, Color }.Where(part => part.Length > 0));

    /// <summary>Nome completo para listas, como "Camisa polo · M · Preta".</summary>
    public string FullName => VariationName.Length == 0 ? Name : $"{Name} · {VariationName}";

    /// <summary>Variações desativadas e produtos desativados não são vendidos nem oferecidos para etiquetas.</summary>
    public bool IsAvailable => IsActive && Family is not { IsActive: false };

    /// <summary>Remove espaços das pontas e troca quebras de linha e tabulações coladas por espaço.</summary>
    public void Normalize()
    {
        Name = TextCleaner.Line(Name);
        Code = TextCleaner.Line(Code);
        Size = TextCleaner.Line(Size);
        Color = TextCleaner.Line(Color);
        Barcode = TextCleaner.Line(Barcode);
    }

    /// <summary>Cópia independente, inclusive dos dados comuns; as outras variações não vão junto.</summary>
    public Product Clone()
    {
        var copy = (Product)MemberwiseClone();
        copy.Family = Family?.CloneWithoutVariations();
        return copy;
    }

    public override string ToString() => FullName;
}
