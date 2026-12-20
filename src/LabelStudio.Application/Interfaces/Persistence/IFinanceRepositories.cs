using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Cadastro de fornecedores, ligado aos produtos, às entradas de mercadoria e às contas a pagar.</summary>
public interface ISupplierRepository
{
    /// <param name="filter">Escolha.</param>
    /// <param name="page">Página.</param>
    /// <param name="today">Dia de hoje na loja, para separar o que venceu.</param>
    /// <param name="zone">Fuso da loja, para o período das compras.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<PagedResult<SupplierSummary>> SearchAsync(
        SupplierFilter filter, PageRequest page, DateOnly today, TimeZoneInfo zone, CancellationToken cancellationToken = default);

    /// <summary>Os ativos, em ordem alfabética, para escolher em listas.</summary>
    Task<IReadOnlyList<Supplier>> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Grava o fornecedor. Ao mudar o nome, os produtos ligados a ele passam a mostrar o nome novo.</summary>
    Task<IReadOnlyList<ValidationIssue>> SaveAsync(Supplier supplier, CancellationToken cancellationToken = default);

    /// <summary>Apaga um fornecedor sem produtos, compras nem contas; com eles, só o desativa.</summary>
    /// <returns>Verdadeiro quando o registro deixou de existir.</returns>
    Task<bool> RemoveAsync(int id, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Cadastra e liga os fornecedores digitados nos produtos que ainda não estão ligados a um cadastro.</summary>
    /// <returns>Quantos nomes foram ligados.</returns>
    Task<int> LinkProductsAsync(DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Variações dos produtos do fornecedor, com o saldo.</summary>
    Task<IReadOnlyList<Product>> GetProductsAsync(int supplierId, CancellationToken cancellationToken = default);
}

/// <summary>Contas a pagar e os pagamentos delas. Nada é apagado.</summary>
public interface IPayableRepository
{
    /// <summary>Das que vencem antes às que vencem depois, com o fornecedor e os pagamentos.</summary>
    /// <param name="filter">Escolha.</param>
    /// <param name="today">Dia de hoje na loja, para separar o que venceu.</param>
    /// <param name="zone">Fuso da loja, para o período de lançamento.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<IReadOnlyList<Payable>> SearchAsync(PayableFilter filter, DateOnly today, TimeZoneInfo zone, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Payable>> FindAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Contas pagas, ao menos em parte, por um pagamento.</summary>
    Task<IReadOnlyList<int>> FindByPaymentAsync(Guid batchId, CancellationToken cancellationToken = default);

    /// <summary>Grava as parcelas de um lançamento, tudo ou nada.</summary>
    Task<IReadOnlyList<Payable>> AddAsync(IReadOnlyList<Payable> payables, CancellationToken cancellationToken = default);

    /// <summary>Altera contas na mesma transação, a partir do que está gravado.</summary>
    Task<OperationResult<IReadOnlyList<Payable>>> ChangeAsync(
        IReadOnlyCollection<int> ids, Func<IReadOnlyList<Payable>, IReadOnlyList<ValidationIssue>> change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Paga contas na mesma transação. Quando o dinheiro sai da gaveta, a despesa é lançada no caixa aberto antes, e o identificador
    /// dela chega a <paramref name="pay"/>; com o caixa fechado, nada é gravado.
    /// </summary>
    /// <param name="ids">Contas pagas.</param>
    /// <param name="batchId">Pagamento; se já foi gravado, nada muda, nem no caixa.</param>
    /// <param name="fromDrawer">Despesa a lançar no caixa aberto; nula quando o dinheiro não saiu da gaveta.</param>
    /// <param name="pay">Registra o pagamento nas contas lidas.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<IReadOnlyList<Payable>>> PayAsync(
        IReadOnlyCollection<int> ids,
        Guid batchId,
        CashEntry? fromDrawer,
        Func<IReadOnlyList<Payable>, int?, IReadOnlyList<ValidationIssue>> pay,
        CancellationToken cancellationToken = default);
}
