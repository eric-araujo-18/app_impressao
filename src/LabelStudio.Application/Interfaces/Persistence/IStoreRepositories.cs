using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Categorias e subcategorias.</summary>
public interface ICategoryRepository
{
    /// <summary>Todas, com as principais em ordem alfabética e cada uma seguida das suas subcategorias.</summary>
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CategorySummary>> GetSummariesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ValidationIssue>> SaveAsync(Category category, CancellationToken cancellationToken = default);

    /// <summary>Apaga uma categoria depois de passar os produtos dela para outra, ou para nenhuma.</summary>
    Task<IReadOnlyList<ValidationIssue>> DeleteAsync(
        int id, int? moveProductsTo, DateTime now, CancellationToken cancellationToken = default);
}

/// <summary>Movimentações de estoque. O saldo de um produto só muda por aqui e pelas vendas.</summary>
public interface IStockRepository
{
    Task<PagedResult<StockMovement>> GetMovementsAsync(MovementFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Lançamentos manuais. O saldo nunca fica negativo por eles: só uma venda pode fazer isso, quando a loja permite.</summary>
    Task<IReadOnlyList<ValidationIssue>> RegisterAsync(
        IReadOnlyCollection<StockMovement> movements, CancellationToken cancellationToken = default);

    /// <summary>Lança a diferença entre o saldo e a quantidade contada, lida dentro da transação.</summary>
    /// <param name="movement">Movimentação com o saldo final em <see cref="StockMovement.Balance"/>.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<IReadOnlyList<ValidationIssue>> AdjustAsync(StockMovement movement, CancellationToken cancellationToken = default);
}

/// <summary>Cadastro de clientes.</summary>
public interface ICustomerRepository
{
    Task<PagedResult<Customer>> SearchAsync(string? text, PageRequest page, CancellationToken cancellationToken = default);

    Task<Customer?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<Customer?> FindByDocumentAsync(string document, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ValidationIssue>> SaveAsync(Customer customer, CancellationToken cancellationToken = default);

    /// <summary>Apaga um cliente sem vendas; com vendas, apaga os dados pessoais e mantém as vendas.</summary>
    /// <returns>Verdadeiro quando o registro deixou de existir.</returns>
    Task<bool> RemoveAsync(int id, DateTime now, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

/// <summary>O que é preciso para gravar uma venda em uma única transação.</summary>
/// <param name="PublicId">Identificador da venda em preparação.</param>
/// <param name="ProductIds">Variações vendidas.</param>
/// <param name="CustomerId">Cliente, quando identificado.</param>
/// <param name="AllowsNegativeStock">Se a loja aceita vender sem saldo.</param>
/// <param name="Create">Monta a venda com os dados atuais do cadastro.</param>
public sealed record SaleRegistration(
    Guid PublicId,
    IReadOnlyCollection<int> ProductIds,
    int? CustomerId,
    bool AllowsNegativeStock,
    Func<SaleContext, OperationResult<Sale>> Create);

/// <summary>Registro de vendas. Nenhuma é apagada.</summary>
public interface ISaleRepository
{
    /// <summary>Da mais recente para a mais antiga, com itens e pagamentos.</summary>
    Task<PagedResult<Sale>> SearchAsync(SaleFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<SaleSummary> SummarizeAsync(SaleFilter filter, CancellationToken cancellationToken = default);

    Task<Sale?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Grava a venda, numera e baixa o estoque, tudo ou nada.</summary>
    Task<OperationResult<Sale>> RegisterAsync(SaleRegistration registration, CancellationToken cancellationToken = default);

    /// <summary>Altera uma venda e o estoque correspondente na mesma transação, a partir do que está gravado.</summary>
    Task<OperationResult<Sale>> ChangeAsync(int id, Func<Sale, SaleChange> change, CancellationToken cancellationToken = default);

    /// <summary>Quando cada variação foi vendida pela última vez, sem contar as vendas canceladas.</summary>
    /// <returns>O momento, em UTC, por <see cref="Product.Id"/>; as nunca vendidas ficam de fora.</returns>
    Task<IReadOnlyDictionary<int, DateTime>> GetLastSoldAsync(CancellationToken cancellationToken = default);
}

/// <summary>Imagens avulsas guardadas no banco, como o logotipo da loja. As fotos dos produtos são gravadas com o produto.</summary>
public interface IPictureRepository
{
    Task<byte[]?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <returns>O identificador da imagem.</returns>
    Task<int> AddAsync(byte[] content, DateTime createdAtUtc, CancellationToken cancellationToken = default);

    Task RemoveAsync(int id, CancellationToken cancellationToken = default);
}

/// <summary>Gravação das importações de planilhas.</summary>
public interface IImportRepository
{
    /// <summary>Grava categorias, produtos e clientes em uma única transação: tudo ou nada.</summary>
    /// <returns>Os problemas que impediram a gravação; vazio quando tudo foi gravado.</returns>
    Task<IReadOnlyList<ValidationIssue>> SaveAsync(ImportBatch batch, CancellationToken cancellationToken = default);
}

/// <summary>Histórico das cópias de segurança.</summary>
public interface IBackupRepository
{
    /// <summary>Da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<BackupRecord>> GetRecentAsync(int count, CancellationToken cancellationToken = default);

    /// <summary>Todas as de um tipo, da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<BackupRecord>> GetAllAsync(BackupKind kind, CancellationToken cancellationToken = default);

    /// <summary>A mais recente de um tipo e situação.</summary>
    Task<BackupRecord?> FindLastAsync(BackupKind kind, bool succeeded, CancellationToken cancellationToken = default);

    Task AddAsync(BackupRecord record, CancellationToken cancellationToken = default);

    Task RemoveAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
}
