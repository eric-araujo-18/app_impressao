using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>Foto de produto ou logotipo. Fica no banco, e não em arquivos soltos, para ir junto na cópia de segurança.</summary>
public sealed class Picture
{
    public int Id { get; set; }

    public byte[] Content { get; set; } = [];

    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Último número usado em uma sequência. Nunca diminui, portanto nenhum número é repetido.</summary>
public sealed class NumberSequence
{
    public const string ProductCode = "ProductCode";
    public const string Barcode = "Barcode";
    public const string Sale = "Sale";
    public const string CashSession = "CashSession";

    public string Name { get; set; } = string.Empty;

    public long Value { get; set; }
}

/// <summary>Cópia de segurança feita, ou que deveria ter sido feita e falhou.</summary>
public sealed class BackupRecord
{
    public int Id { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public BackupKind Kind { get; set; }

    public string File { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public bool Succeeded { get; set; }

    public string Message { get; set; } = string.Empty;
}

/// <summary>Pedido de etiquetas feito pelo StockManager, à espera do LabelStudio.</summary>
public sealed class LabelRequest
{
    public int Id { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public List<LabelRequestItem> Items { get; set; } = [];
}

public sealed class LabelRequestItem
{
    public int Id { get; set; }

    public int LabelRequestId { get; set; }

    /// <summary><see cref="Product.PublicId"/> do produto; os dados são lidos do cadastro no momento da impressão.</summary>
    public Guid ProductPublicId { get; set; }

    /// <summary>Etiquetas a imprimir.</summary>
    public int Quantity { get; set; }

    /// <summary>Usa na etiqueta o preço promocional em vez do preço de venda.</summary>
    public bool UsesPromotionalPrice { get; set; }

    /// <summary>Deixa sem o preço de varejo, mesmo que o modelo tenha o campo.</summary>
    public bool HidesPrice { get; set; }

    /// <summary>Deixa sem o preço de atacado, mesmo que o modelo tenha o campo.</summary>
    public bool HidesWholesalePrice { get; set; }
}
