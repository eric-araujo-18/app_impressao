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

    /// <summary>Parcelas mensais pagas na loja, com o carnê impresso no nome do cliente.</summary>
    Carne = 8,

    /// <summary>Cheque, à vista ou para depositar depois.</summary>
    Cheque = 9,

    /// <summary>Venda anotada na conta do cliente, para pagar depois.</summary>
    StoreTab = 10,

    Other = 99,
}

/// <summary>Situação de uma parcela a receber, calculada a cada consulta.</summary>
public enum ReceivableStatus
{
    /// <summary>Em aberto, com o vencimento ainda por vir ou hoje.</summary>
    OnTime = 1,

    Overdue = 2,

    /// <summary>Recebida em parte; pode também estar vencida.</summary>
    Partial = 3,

    Received = 4,

    /// <summary>Uma devolução tirou todo o valor, sem nada ter sido pago.</summary>
    Waived = 5,
}

/// <summary>Lançamento no caixa além das vendas. Os números são gravados: nunca reutilize um deles.</summary>
public enum CashEntryKind
{
    /// <summary>Reforço: dinheiro colocado na gaveta, como troco trazido do banco.</summary>
    Addition = 1,

    /// <summary>Sangria: dinheiro retirado da gaveta para guardar ou depositar.</summary>
    Withdrawal = 2,

    /// <summary>Despesa paga com o dinheiro da gaveta.</summary>
    Expense = 3,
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
        PaymentMethod.Carne => "Carnê",
        PaymentMethod.Cheque => "Cheque",
        PaymentMethod.StoreTab => "Fiado",
        _ => "Outro",
    };

    public static bool IsCard(this PaymentMethod method) => method is PaymentMethod.CreditCard or PaymentMethod.DebitCard;

    /// <summary>Costuma ser paga depois da venda: o recebido começa em zero e o valor vai para Contas a receber.</summary>
    public static bool IsDeferred(this PaymentMethod method) =>
        method is PaymentMethod.BankSlip or PaymentMethod.Carne or PaymentMethod.Cheque or PaymentMethod.StoreTab;

    /// <summary>Só pode ser dada a um cliente identificado, que é quem vai pagar depois.</summary>
    public static bool RequiresCustomer(this PaymentMethod method) => method is PaymentMethod.Carne or PaymentMethod.StoreTab;

    /// <summary>Formas em que o cliente paga uma parcela: as que não são, elas mesmas, a prazo.</summary>
    public static bool CanSettleInstallments(this PaymentMethod method) => !method.IsDeferred();

    public static string ToDisplayName(this ReceivableStatus status) => status switch
    {
        ReceivableStatus.Overdue => "Vencida",
        ReceivableStatus.Partial => "Paga em parte",
        ReceivableStatus.Received => "Recebida",
        ReceivableStatus.Waived => "Abatida",
        _ => "No prazo",
    };

    public static string ToDisplayName(this CashEntryKind kind) => kind switch
    {
        CashEntryKind.Addition => "Reforço",
        CashEntryKind.Withdrawal => "Sangria",
        _ => "Despesa",
    };

    /// <summary>Reforços aumentam o dinheiro da gaveta; sangrias e despesas diminuem.</summary>
    public static int Sign(this CashEntryKind kind) => kind == CashEntryKind.Addition ? 1 : -1;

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
