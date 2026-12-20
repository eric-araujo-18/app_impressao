using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Services;

/// <summary>Cadastro, estoque e etiquetas de produtos: ações oferecidas em mais de uma tela.</summary>
public sealed class CatalogCoordinator(
    ICatalogService catalog,
    ICategoryService categories,
    IStockService stock,
    ISupplierService suppliers,
    LabelsViewModel labels,
    ISettingsService settings,
    PageServices services,
    TimeProvider clock)
{
    public Task<ProductFamily?> AddAsync(int? categoryId = null) => AddAsync(new ProductFamily { CategoryId = categoryId, Variations = [new Product()] });

    /// <summary>Abre a janela de produto novo já com os dados digitados em outro lugar, como no formulário da tela de Produtos.</summary>
    public Task<ProductFamily?> AddAsync(ProductFamily draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return services.Guard.RunAsync(AccessRight.EditProducts, "cadastrar produtos", () => EditAsync(draft));
    }

    /// <summary>Avisa que o produto foi gravado e oferece as etiquetas dele.</summary>
    public void AnnounceSaved(ProductFamily saved, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(saved);
        services.Notifications.ShowSuccess(
            isNew ? $"{saved.Name} foi cadastrado com o código {saved.Code}." : $"{saved.Name} foi atualizado.",
            "Imprimir etiquetas",
            () => PrintLabelsSafely(saved));
    }

    public Task<ProductFamily?> EditAsync(int familyId) => services.Guard.RunAsync(AccessRight.EditProducts, "alterar produtos", async () =>
    {
        if (await catalog.FindAsync(familyId) is { } family)
        {
            return await EditAsync(family);
        }

        services.Notifications.ShowError("Este produto não existe mais.");
        services.Store.NotifyChanged();
        return null;
    });

    /// <summary>Cria ou altera uma categoria.</summary>
    /// <returns>A categoria gravada, ou nulo quando o usuário desiste.</returns>
    public Task<Category?> EditCategoryAsync(Category category) => services.Guard.RunAsync(
        AccessRight.EditProducts,
        "cadastrar e alterar categorias",
        async () => await services.Dialogs.ShowAsync(new CategoryDialogViewModel(category, await categories.GetAllAsync(), categories, services.Dialogs)));

    /// <param name="action">Entrada, saída ou ajuste.</param>
    /// <param name="variations">Variações entre as quais escolher.</param>
    public async Task MoveStockAsync(StockAction action, IReadOnlyList<Product> variations)
    {
        ArgumentNullException.ThrowIfNull(variations);
        var (right, text) = action switch
        {
            StockAction.Entry => (AccessRight.StockEntries, "registrar entradas de estoque"),
            StockAction.Exit => (AccessRight.StockAdjustments, "registrar saídas de estoque"),
            _ => (AccessRight.StockAdjustments, "ajustar o saldo do estoque"),
        };
        await services.Guard.RunAsync(right, text, async () =>
        {
            var dialog = new StockEntryDialogViewModel(
                action,
                variations,
                selected: null,
                stock,
                services.Dialogs,
                action == StockAction.Entry ? await suppliers.GetActiveAsync() : null,
                services.Access.Has(AccessRight.ViewCosts));
            if (await services.Dialogs.ShowAsync(dialog) is not null)
            {
                services.Notifications.ShowSuccess($"Estoque de {dialog.Product!.FullName} atualizado.");
            }
        });
    }

    /// <summary>Leva os produtos à tela de Etiquetas, uma de cada, para acertar as quantidades e imprimir pelo LabelStudio.</summary>
    public void PrintLabels(IReadOnlyList<Product> variations)
    {
        ArgumentNullException.ThrowIfNull(variations);
        var available = variations.Where(variation => variation.IsAvailable).ToList();
        if (available.Count == 0)
        {
            services.Notifications.ShowInfo("Os produtos escolhidos estão desativados. Reative-os para imprimir etiquetas.");
            return;
        }

        labels.Add(available);
        services.Navigation.GoTo(StorePage.Labels);
    }

    private async Task<ProductFamily?> EditAsync(ProductFamily family)
    {
        var data = new ProductEditorData(
            family,
            await CategoryOption.GetChoicesAsync(categories, family.CategoryId),
            await catalog.GetSuggestionsAsync(),
            family.PictureId is { } picture ? await catalog.GetPictureAsync(picture) : null,
            settings.Current.Store.GeneratesBarcodes,
            DateOnly.FromDateTime(clock.GetLocalNow().DateTime),
            services.Access.Has(AccessRight.ViewCosts),
            settings.Current.Store.UsesCategories);
        var editor = new ProductEditorViewModel(data, () => EditCategoryAsync(new Category()), catalog, services.Dialogs, services.Files);
        if (await services.Dialogs.ShowAsync(editor) is not { } saved)
        {
            return null;
        }

        AnnounceSaved(saved, family.Id == 0);
        return saved;
    }

    /// <summary>Um aviso não tem quem trate a falha da ação dele.</summary>
    private void PrintLabelsSafely(ProductFamily family)
    {
        try
        {
            PrintLabels(WithFamily(family));
        }
        catch (Exception exception)
        {
            services.Errors.Report(exception, "Falha ao pedir etiquetas.");
        }
    }

    /// <summary>Variações de um produto, cada uma com a referência a ele, como as que vêm das pesquisas.</summary>
    public static IReadOnlyList<Product> WithFamily(ProductFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);
        foreach (var variation in family.Variations)
        {
            variation.Family ??= family;
        }

        return family.Variations;
    }
}
