using LabelStudio.Domain.Services;

namespace LabelStudio.Application.DTOs;

/// <summary>Dados da loja, como aparecem nas configurações do StockManager.</summary>
public sealed record StoreProfile
{
    public const int NameMaxLength = 120;
    public const int AddressMaxLength = 200;

    /// <summary>Nome da loja: o mesmo que vem preenchido nas etiquetas novas do LabelStudio.</summary>
    public string Name { get; init; } = string.Empty;

    public string TradeName { get; init; } = string.Empty;

    /// <summary>CNPJ; opcional.</summary>
    public string Document { get; init; } = string.Empty;

    public string Phone { get; init; } = string.Empty;

    public string WhatsApp { get; init; } = string.Empty;

    /// <summary>Endereço em uma linha, como sai nos relatórios.</summary>
    public string Address { get; init; } = string.Empty;

    public static StoreProfile From(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new()
        {
            Name = settings.DefaultStoreName,
            TradeName = settings.Store.TradeName,
            Document = settings.Store.Document,
            Phone = settings.Store.Phone,
            WhatsApp = settings.Store.WhatsApp,
            Address = settings.Store.Address,
        };
    }

    /// <summary>Sem espaços sobrando; documento e telefones só com os caracteres que contam.</summary>
    public StoreProfile Normalize() => new()
    {
        Name = TextCleaner.Line(Name),
        TradeName = TextCleaner.Line(TradeName),
        Document = TaxDocument.Clean(Document),
        Phone = TextCleaner.Digits(Phone),
        WhatsApp = TextCleaner.Digits(WhatsApp),
        Address = TextCleaner.Line(Address),
    };
}
