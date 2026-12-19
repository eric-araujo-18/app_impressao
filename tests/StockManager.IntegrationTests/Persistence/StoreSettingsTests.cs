using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Dados e regras da loja, logotipo e pasta de dados.</summary>
public sealed class StoreSettingsTests : StoreTest
{
    private IStoreSettingsService Store => App.Get<IStoreSettingsService>();

    private ISettingsService Settings => App.Get<ISettingsService>();

    private StoreOptions Current => StoreOptions.From(Settings.Current);

    [Fact]
    public async Task Dados_da_loja_sao_normalizados_e_o_LabelStudio_os_le_do_banco()
    {
        var result = await Store.SaveAsync(
            Current with
            {
                Profile = new StoreProfile
                {
                    Name = "  Moda Bela ",
                    TradeName = "Moda Bela Comércio Ltda",
                    Document = "11.222.333/0001-81",
                    Phone = "(85) 3222-1234",
                    WhatsApp = "(85) 99876-5432",
                    Address = "Rua das Flores, 100 - Centro - Fortaleza/CE",
                },
                MaxDiscountPercent = 12.5m,
                PaymentMethods = [PaymentMethod.Cash, PaymentMethod.Pix, PaymentMethod.Cash],
                AllowsNegativeStock = true,
                GeneratesBarcodes = false,
            },
            Token);
        Assert.True(result.Succeeded, result.ErrorMessage);

        using var labels = await OpenCompanionAsync();
        var settings = labels.Get<ISettingsService>().Current;
        Assert.Equal("Moda Bela", settings.DefaultStoreName);
        Assert.Equal(
            ("Moda Bela Comércio Ltda", "11222333000181", "8532221234", "85998765432"),
            (settings.Store.TradeName, settings.Store.Document, settings.Store.Phone, settings.Store.WhatsApp));
        Assert.Equal([PaymentMethod.Pix, PaymentMethod.Cash], settings.Store.PaymentMethods);
        Assert.Equal((12.5m, true, false), (settings.Store.MaxDiscountPercent, settings.Store.AllowsNegativeStock, settings.Store.GeneratesBarcodes));
    }

    [Fact]
    public async Task Configuracoes_antigas_ganham_o_carne_uma_vez_so()
    {
        // Banco de uma versão anterior: só PIX e dinheiro, e funcionários que vendem.
        await using (var database = await OpenDatabaseAsync())
        {
            await database.Database.ExecuteSqlRawAsync("DELETE FROM ApplicationSettings WHERE Key = 'Settings.Revision'", Token);
            await database.Database.ExecuteSqlRawAsync(
                "INSERT OR REPLACE INTO ApplicationSettings (Key, Value, UpdatedAtUtc) VALUES ('Sales.PaymentMethods', 'Pix;Cash', '2026-01-01 00:00:00'), ('Users.EmployeePermissions', 'RegisterSales', '2026-01-01 00:00:00')",
                Token);
        }

        await Settings.LoadAsync(Token);
        Assert.Equal([PaymentMethod.Pix, PaymentMethod.Cash, PaymentMethod.Carne, PaymentMethod.Cheque, PaymentMethod.StoreTab], Settings.Current.Store.PaymentMethods);
        Assert.Equal([AccessRight.RegisterSales, AccessRight.OperateCashRegister], Settings.Current.Store.EmployeePermissions);

        // A loja desliga o cheque, e ele não volta ao abrir de novo.
        var saved = await Store.SaveAsync(Current with { Profile = new StoreProfile { Name = "Moda Bela" }, PaymentMethods = [PaymentMethod.Pix, PaymentMethod.Cash, PaymentMethod.Carne] }, Token);
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        using var other = await OpenCompanionAsync(SingleInstance.StockManager);
        Assert.Equal([PaymentMethod.Pix, PaymentMethod.Cash, PaymentMethod.Carne], other.Get<ISettingsService>().Current.Store.PaymentMethods);
        await Settings.LoadAsync(Token);
        Assert.Equal([PaymentMethod.Pix, PaymentMethod.Cash, PaymentMethod.Carne], Settings.Current.Store.PaymentMethods);
        Assert.Equal([AccessRight.RegisterSales, AccessRight.OperateCashRegister], Settings.Current.Store.EmployeePermissions);
    }

    [Fact]
    public async Task Dados_errados_sao_todos_apontados_e_nada_e_gravado()
    {
        var before = Settings.Current;
        var result = await Store.SaveAsync(
            Current with
            {
                Profile = new StoreProfile { Name = " ", Document = "11.222.333/0001-82", Phone = "3222-1234" },
                MaxDiscountPercent = 120,
                PaymentMethods = [],
            },
            Token);

        Assert.False(result.Succeeded);
        Assert.Equal(
            ["store.name.required", "store.document.cnpj", "store.phone.length", "store.discount.range", "store.payment.required"],
            result.Issues.Select(issue => issue.Code));
        Assert.Same(before, Settings.Current);
    }

    [Fact]
    public async Task Funcionario_nao_altera_configuracoes_logotipo_nem_pasta_de_dados()
    {
        await CreateAccountsAsync();
        var before = Settings.Current;
        var target = Path.Combine(App.BaseDirectory, "Outra pasta");

        OperationResult[] results =
        [
            await Store.SaveAsync(Current with { MaxDiscountPercent = 50 }, Token),
            await Store.SetLogoAsync([1, 2, 3], Token),
            await Store.MoveDataAsync(target, Token),
        ];

        Assert.All(results, result => Assert.Equal(AccessControl.DeniedCode, Assert.Single(result.Issues).Code));
        Assert.Same(before, Settings.Current);
        Assert.False(Directory.Exists(target));
        await using var context = await OpenDatabaseAsync();
        Assert.False(await context.Pictures.AnyAsync(Token));
    }

    [Fact]
    public async Task Logotipo_novo_apaga_o_anterior_e_pode_ser_retirado()
    {
        Assert.Null(await Store.GetLogoAsync(Token));
        Assert.True((await Store.SetLogoAsync([1, 2, 3], Token)).Succeeded);
        var first = Settings.Current.Store.LogoId;
        Assert.Equal([1, 2, 3], await Store.GetLogoAsync(Token));

        Assert.True((await Store.SetLogoAsync([4, 5], Token)).Succeeded);
        Assert.Equal([4, 5], await Store.GetLogoAsync(Token));
        await using (var context = await OpenDatabaseAsync())
        {
            Assert.False(await context.Pictures.AnyAsync(picture => picture.Id == first, Token));
        }

        var huge = await Store.SetLogoAsync(new byte[StoreSettingsService.MaxLogoBytes + 1], Token);
        Assert.Equal("store.logo.size", Assert.Single(huge.Issues).Code);
        Assert.Equal([4, 5], await Store.GetLogoAsync(Token));

        Assert.True((await Store.SetLogoAsync(null, Token)).Succeeded);
        Assert.Null(Settings.Current.Store.LogoId);
        Assert.Null(await Store.GetLogoAsync(Token));
        await using var check = await OpenDatabaseAsync();
        Assert.False(await check.Pictures.AnyAsync(Token));
    }

    [Fact]
    public async Task Pasta_de_dados_nova_recebe_uma_copia_e_vale_a_partir_da_proxima_abertura()
    {
        var same = await Store.MoveDataAsync(App.BaseDirectory, Token);
        Assert.Equal("store.folder", Assert.Single(same.Issues).Code);

        var target = Path.Combine(App.BaseDirectory, "Dados da loja");
        var moved = await Store.MoveDataAsync(target, Token);

        Assert.True(moved.Succeeded, moved.ErrorMessage);
        Assert.True(new DataLocation(App.BaseDirectory).ContainsData(target));
        Assert.Equal(target, new DataLocation(App.BaseDirectory).DataDirectory);
        Assert.Equal(App.BaseDirectory, App.Location.DataDirectory);
    }
}
