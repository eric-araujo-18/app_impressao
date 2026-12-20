namespace LabelStudio.Domain.Enums;

/// <summary>Do que é a conta a pagar. Os números são gravados: nunca reutilize um deles.</summary>
public enum PayableCategory
{
    /// <summary>Compra de mercadoria para revender.</summary>
    Merchandise = 1,
    Rent = 2,
    Energy = 3,
    Water = 4,
    Phone = 5,
    Payroll = 6,
    Taxes = 7,
    Services = 8,

    /// <summary>Tarifas do banco e da maquininha de cartão.</summary>
    Fees = 9,
    Marketing = 10,
    Loans = 11,
    Other = 99,
}

/// <summary>Situação de uma conta a pagar, calculada a cada consulta.</summary>
public enum PayableStatus
{
    /// <summary>Em aberto, com o vencimento hoje ou depois.</summary>
    OnTime = 1,

    Overdue = 2,

    /// <summary>Paga em parte; pode também estar vencida.</summary>
    Partial = 3,

    Paid = 4,

    /// <summary>Lançada por engano ou desistida; não conta nos totais.</summary>
    Cancelled = 5,
}

/// <summary>Como as parcelas de uma conta lançada de uma vez dividem o valor.</summary>
public enum InstallmentMode
{
    /// <summary>O valor informado é o total, dividido entre as parcelas, como numa compra em 30/60/90 dias.</summary>
    Split = 1,

    /// <summary>Cada parcela tem o valor informado, como o aluguel de todo mês.</summary>
    Repeat = 2,
}

/// <summary>Textos das contas a pagar.</summary>
public static class PayableText
{
    public static string ToDisplayName(this PayableCategory category) => category switch
    {
        PayableCategory.Merchandise => "Mercadorias",
        PayableCategory.Rent => "Aluguel e condomínio",
        PayableCategory.Energy => "Energia elétrica",
        PayableCategory.Water => "Água",
        PayableCategory.Phone => "Telefone e internet",
        PayableCategory.Payroll => "Salários e encargos",
        PayableCategory.Taxes => "Impostos e taxas",
        PayableCategory.Services => "Serviços (contador, manutenção)",
        PayableCategory.Fees => "Tarifas do banco e da maquininha",
        PayableCategory.Marketing => "Propaganda",
        PayableCategory.Loans => "Empréstimos e financiamentos",
        _ => "Outras despesas",
    };

    public static string ToDisplayName(this PayableStatus status) => status switch
    {
        PayableStatus.Overdue => "Vencida",
        PayableStatus.Partial => "Paga em parte",
        PayableStatus.Paid => "Paga",
        PayableStatus.Cancelled => "Cancelada",
        _ => "A vencer",
    };
}
