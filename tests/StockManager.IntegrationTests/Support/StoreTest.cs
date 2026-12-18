using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace StockManager.IntegrationTests.Support;

/// <summary>Teste com uma loja vazia, aberta pelo StockManager em uma pasta temporária.</summary>
public abstract class StoreTest : IAsyncLifetime
{
    private protected FixedClock Clock { get; } = new();

    private protected AppFixture App { get; private set; } = null!;

    private protected static CancellationToken Token => TestContext.Current.CancellationToken;

    private protected ICatalogService Catalog => App.Get<ICatalogService>();

    private protected IStockService Stock => App.Get<IStockService>();

    private protected ICustomerService Customers => App.Get<ICustomerService>();

    private protected ISaleService Sales => App.Get<ISaleService>();

    private protected IUserService Users => App.Get<IUserService>();

    private protected AccessControl Access => App.Get<AccessControl>();

    private protected const string AdminPassword = "balcao-2026";

    private protected const string EmployeePassword = "caixa-2026";

    public virtual async ValueTask InitializeAsync()
    {
        App = new AppFixture(application: SingleInstance.StockManager, clock: Clock);
        await StartAsync(App);
    }

    public virtual ValueTask DisposeAsync()
    {
        App.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    private protected static async Task StartAsync(AppFixture app)
    {
        await app.Get<IDatabaseInitializer>().InitializeAsync(Token);
        await app.Get<ISettingsService>().LoadAsync(Token);
    }

    /// <summary>Outro aplicativo aberto sobre os mesmos dados.</summary>
    private protected async Task<AppFixture> OpenCompanionAsync(string application = SingleInstance.LabelStudio)
    {
        var companion = new AppFixture(App.BaseDirectory, application, Clock);
        await StartAsync(companion);
        return companion;
    }

    /// <summary>Cadastra a administradora Carla e o funcionário Davi, e deixa Davi conectado.</summary>
    private protected async Task<(UserAccount Admin, UserAccount Employee)> CreateAccountsAsync()
    {
        var created = await Users.CreateAdministratorAsync(new NewAccount("Carla", "carla", AdminPassword, AdminPassword), Token);
        Assert.True(created.Succeeded, created.ErrorMessage);
        var admin = Access.User!;
        var employee = await Users.SaveAsync(new UserAccount { Name = "Davi", Login = "davi" }, EmployeePassword, EmployeePassword, Token);
        Assert.True(employee.Succeeded, employee.ErrorMessage);
        Assert.True((await Users.SignInAsync("davi", EmployeePassword, Token)).Succeeded);
        return (admin, employee.Value!);
    }

    private protected Task ConfigureAsync(Func<StoreSettings, StoreSettings> change) =>
        App.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = change(settings.Store) }, Token);

    private protected async Task<LabelStudioDbContext> OpenDatabaseAsync() =>
        await App.Get<IDbContextFactory<LabelStudioDbContext>>().CreateDbContextAsync(Token);

    /// <summary>Produto sem grade, já com saldo.</summary>
    private protected async Task<Product> AddProductAsync(string name, decimal price, decimal stock = 10, Action<ProductFamily>? change = null)
    {
        var variation = new Product();
        var family = new ProductFamily { Name = name, Price = price, Variations = [variation] };
        change?.Invoke(family);
        return (await SaveAsync(family, new Dictionary<Guid, decimal> { [variation.PublicId] = stock })).Variations[0];
    }

    private protected async Task<ProductFamily> SaveAsync(ProductFamily family, IReadOnlyDictionary<Guid, decimal>? opening = null)
    {
        var result = await Catalog.SaveAsync(family, opening, cancellationToken: Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private protected async Task<decimal> GetStockAsync(Product product) =>
        (await Catalog.FindAsync(product.FamilyId, Token))!.Variations.Single(variation => variation.Id == product.Id).Stock;

    /// <summary>Venda paga em dinheiro, com o total que a tela teria calculado.</summary>
    private protected static SaleDraft CreateDraft(params (Product Product, decimal Quantity)[] items) => new()
    {
        Items = [.. items.Select(item => new SaleDraftItem(item.Product.Id, item.Quantity, Discount.None))],
        ExpectedTotal = items.Sum(item => Money.Round(item.Product.Price!.Value * item.Quantity)),
        Payments = [Paid(PaymentMethod.Cash, items.Sum(item => Money.Round(item.Product.Price!.Value * item.Quantity)))],
    };

    private protected static SalePayment Paid(PaymentMethod method, decimal amount) =>
        new() { Method = method, Amount = amount, ReceivedAmount = amount };

    private protected async Task<Sale> SellAsync(SaleDraft draft)
    {
        var result = await Sales.RegisterAsync(draft, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private protected async Task<IReadOnlyList<StockMovement>> GetMovementsAsync(Product product) =>
        [.. (await Stock.GetMovementsAsync(new MovementFilter { ProductId = product.Id }, PageRequest.All, Token)).Items.Reverse()];
}
