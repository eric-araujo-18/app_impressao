using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;

namespace LabelStudio.Application.UseCases;

/// <summary>Prepara o banco e as preferências para o StockManager. Impressoras são assunto só do LabelStudio.</summary>
public sealed class StoreStartupUseCase(
    IDatabaseInitializer initializer, ISettingsService settings, ISupplierRepository suppliers, TimeProvider clock)
{
    public async Task<DatabaseStartupResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var database = await initializer.InitializeAsync(cancellationToken);
        await settings.LoadAsync(cancellationToken);

        // Fornecedores digitados nos produtos antes do cadastro de fornecedores, ou vindos de outro programa, ganham o cadastro deles.
        await suppliers.LinkProductsAsync(clock.GetUtcNow().UtcDateTime, cancellationToken);
        return database;
    }
}
