using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.DTOs;

/// <summary>Escolha de fornecedores.</summary>
public sealed record SupplierFilter
{
    /// <summary>Nome, razão social, CNPJ ou CPF, contato, telefone, cidade ou e-mail.</summary>
    public string? Text { get; init; }

    /// <summary>Verdadeiro só os ativos, falso só os inativos e nulo todos.</summary>
    public bool? IsActive { get; init; } = true;

    /// <summary>Só os que entregaram mercadoria neste período, quando informado.</summary>
    public DateRange PurchasedIn { get; init; } = new();
}

/// <summary>Fornecedor com os números da lista.</summary>
/// <param name="Supplier">Cadastro.</param>
/// <param name="ProductCount">Produtos ligados a ele.</param>
/// <param name="LastPurchaseUtc">Última entrada de mercadoria dele.</param>
/// <param name="Open">O que falta pagar a ele.</param>
/// <param name="Overdue">Parte do que falta pagar que já venceu.</param>
public sealed record SupplierSummary(Supplier Supplier, int ProductCount, DateTime? LastPurchaseUtc, decimal Open, decimal Overdue);

/// <summary>Ficha do fornecedor: os produtos dele, as compras e as contas do período.</summary>
/// <param name="Supplier">Cadastro.</param>
/// <param name="Products">Variações ligadas a ele, com o saldo.</param>
/// <param name="Purchases">Entradas de mercadoria dele no período, da mais recente para a mais antiga.</param>
/// <param name="Payables">Contas dele com vencimento no período, mais as que estão em aberto.</param>
public sealed record SupplierFile(Supplier Supplier, IReadOnlyList<Product> Products, IReadOnlyList<StockMovement> Purchases, IReadOnlyList<Payable> Payables)
{
    /// <summary>Valor das compras pelo custo informado em cada entrada; as sem custo não entram.</summary>
    public decimal PurchasedAmount => Purchases.Sum(movement => movement.UnitCost is { } cost ? Domain.Services.Money.Round(cost * movement.Quantity) : 0);

    public decimal PurchasedQuantity => Purchases.Sum(movement => movement.Quantity);

    public decimal Open => Payables.Sum(payable => payable.Open);
}
