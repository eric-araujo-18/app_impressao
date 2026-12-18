namespace LabelStudio.Domain.Enums;

/// <summary>Unidade em que um produto é comprado, estocado e vendido.</summary>
public enum MeasureUnit
{
    Unit = 1,
    Piece = 2,
    Pair = 3,
    Kit = 4,
    Package = 5,
    Box = 6,
    Dozen = 7,
    Meter = 20,
    SquareMeter = 21,
    Kilogram = 22,
    Gram = 23,
    Liter = 24,
    Milliliter = 25,
}

/// <summary>Motivo de uma mudança no estoque. Os números são gravados: nunca reutilize um deles.</summary>
public enum StockMovementKind
{
    InitialStock = 1,
    Import = 2,
    Purchase = 3,
    CustomerReturn = 4,
    SaleCancellation = 5,

    /// <summary>Acerto pela quantidade contada; pode aumentar ou diminuir.</summary>
    Adjustment = 6,

    Sale = 20,
    Withdrawal = 21,
    Loss = 22,
    Damage = 23,
}

/// <summary>De onde veio a movimentação.</summary>
public enum MovementOrigin
{
    Manual = 1,
    ProductForm = 2,
    Import = 3,
    Sale = 4,
}

/// <summary>Situação do saldo em relação ao mínimo.</summary>
public enum StockLevel
{
    Normal = 0,
    Low = 1,
    Out = 2,
}

public enum CustomerKind
{
    Individual = 1,
    Company = 2,
}

/// <summary>Como o cliente pagou, fora deste sistema. Os números são gravados: nunca reutilize um deles.</summary>
public enum PaymentMethod
{
    Pix = 1,
    Cash = 2,
    CreditCard = 3,
    DebitCard = 4,
    BankSlip = 5,
    BankTransfer = 6,
    BankDeposit = 7,
    Other = 99,
}

/// <summary>Quanto da venda o operador informou como recebido.</summary>
public enum PaymentStatus
{
    Paid = 1,
    Pending = 2,
    PartiallyPaid = 3,
    Cancelled = 4,
}

public enum SaleStatus
{
    Completed = 1,
    PartiallyReturned = 2,
    FullyReturned = 3,
    Cancelled = 4,
}

public enum DiscountKind
{
    Amount = 0,
    Percent = 1,
}

public enum BackupKind
{
    Manual = 1,
    Automatic = 2,
}

public enum BackupFrequency
{
    Off = 0,
    Daily = 1,
    Weekly = 2,
}

/// <summary>Papel em que o comprovante da venda é impresso.</summary>
public enum ReceiptPaper
{
    /// <summary>Bobina de impressora térmica de 80 mm, a mais comum nos caixas.</summary>
    Roll80 = 1,
    Roll58 = 2,
    A4 = 3,
}

/// <summary>Nomes de exibição e classificações.</summary>
public static class StoreEnumExtensions
{
    public static string ToDisplayName(this MeasureUnit unit) => unit switch
    {
        MeasureUnit.Piece => "Peça",
        MeasureUnit.Pair => "Par",
        MeasureUnit.Kit => "Kit",
        MeasureUnit.Package => "Pacote",
        MeasureUnit.Box => "Caixa",
        MeasureUnit.Dozen => "Dúzia",
        MeasureUnit.Meter => "Metro",
        MeasureUnit.SquareMeter => "Metro quadrado",
        MeasureUnit.Kilogram => "Quilograma",
        MeasureUnit.Gram => "Grama",
        MeasureUnit.Liter => "Litro",
        MeasureUnit.Milliliter => "Mililitro",
        _ => "Unidade",
    };

    public static string ToAbbreviation(this MeasureUnit unit) => unit switch
    {
        MeasureUnit.Piece => "pç",
        MeasureUnit.Pair => "par",
        MeasureUnit.Kit => "kit",
        MeasureUnit.Package => "pct",
        MeasureUnit.Box => "cx",
        MeasureUnit.Dozen => "dz",
        MeasureUnit.Meter => "m",
        MeasureUnit.SquareMeter => "m²",
        MeasureUnit.Kilogram => "kg",
        MeasureUnit.Gram => "g",
        MeasureUnit.Liter => "L",
        MeasureUnit.Milliliter => "mL",
        _ => "un",
    };

    /// <summary>Medidas contínuas aceitam até três casas decimais; o que se conta só aceita inteiros.</summary>
    public static bool AllowsFractions(this MeasureUnit unit) => unit >= MeasureUnit.Meter;

    public static string ToDisplayName(this StockMovementKind kind) => kind switch
    {
        StockMovementKind.InitialStock => "Estoque inicial",
        StockMovementKind.Import => "Importação",
        StockMovementKind.Purchase => "Entrada",
        StockMovementKind.CustomerReturn => "Devolução",
        StockMovementKind.SaleCancellation => "Cancelamento de venda",
        StockMovementKind.Adjustment => "Ajuste",
        StockMovementKind.Sale => "Venda",
        StockMovementKind.Withdrawal => "Saída",
        StockMovementKind.Loss => "Perda",
        StockMovementKind.Damage => "Avaria",
        _ => kind.ToString(),
    };

    public static string ToDisplayName(this MovementOrigin origin) => origin switch
    {
        MovementOrigin.ProductForm => "Cadastro do produto",
        MovementOrigin.Import => "Importação de planilha",
        MovementOrigin.Sale => "Venda",
        _ => "Lançamento manual",
    };

    public static string ToDisplayName(this StockLevel level) => level switch
    {
        StockLevel.Out => "Sem estoque",
        StockLevel.Low => "Estoque baixo",
        _ => "Normal",
    };

    public static string ToDisplayName(this CustomerKind kind) => kind == CustomerKind.Company ? "Pessoa jurídica" : "Pessoa física";

    public static string ToDisplayName(this PaymentMethod method) => method switch
    {
        PaymentMethod.Pix => "PIX",
        PaymentMethod.Cash => "Dinheiro",
        PaymentMethod.CreditCard => "Cartão de crédito",
        PaymentMethod.DebitCard => "Cartão de débito",
        PaymentMethod.BankSlip => "Boleto bancário",
        PaymentMethod.BankTransfer => "Transferência bancária",
        PaymentMethod.BankDeposit => "Depósito bancário",
        _ => "Outro",
    };

    public static bool IsCard(this PaymentMethod method) => method is PaymentMethod.CreditCard or PaymentMethod.DebitCard;

    public static string ToDisplayName(this PaymentStatus status) => status switch
    {
        PaymentStatus.Paid => "Pago",
        PaymentStatus.PartiallyPaid => "Parcialmente pago",
        PaymentStatus.Cancelled => "Cancelado",
        _ => "Pendente",
    };

    public static string ToDisplayName(this SaleStatus status) => status switch
    {
        SaleStatus.PartiallyReturned => "Devolvida parcialmente",
        SaleStatus.FullyReturned => "Devolvida integralmente",
        SaleStatus.Cancelled => "Cancelada",
        _ => "Concluída",
    };

    public static string ToDisplayName(this BackupKind kind) => kind == BackupKind.Automatic ? "Automática" : "Manual";

    public static string ToDisplayName(this ReceiptPaper paper) => paper switch
    {
        ReceiptPaper.Roll58 => "Bobina de 58 mm",
        ReceiptPaper.A4 => "Folha A4",
        _ => "Bobina de 80 mm",
    };

    public static string ToDisplayName(this BackupFrequency frequency) => frequency switch
    {
        BackupFrequency.Daily => "Todos os dias",
        BackupFrequency.Weekly => "Uma vez por semana",
        _ => "Desligada",
    };
}
