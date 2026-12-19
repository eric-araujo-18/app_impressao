using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Application;

public sealed class TextAndSettingsTests
{
    [Theory]
    [InlineData("59,90", 59.90)]
    [InlineData("59.90", 59.90)]
    [InlineData("59.9", 59.9)]
    [InlineData("1.234,50", 1234.5)]
    [InlineData("1234,5", 1234.5)]
    [InlineData("R$ 10", 10)]
    [InlineData("r$1.234", 1234)]
    [InlineData("0,005", 0.01)]
    public void Interpreta_precos_digitados_de_varias_formas(string text, double expected)
    {
        Assert.True(ElementTextResolver.TryParsePrice(text, out var price));
        Assert.Equal((decimal)expected, price);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("R$")]
    public void Preco_vazio_e_aceito_como_nao_informado(string text)
    {
        Assert.True(ElementTextResolver.TryParsePrice(text, out var price));
        Assert.Null(price);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("10,5,3")]
    [InlineData("1e5")]
    public void Preco_invalido_e_recusado(string text) => Assert.False(ElementTextResolver.TryParsePrice(text, out _));

    [Fact]
    public void Preco_sai_no_padrao_brasileiro() => Assert.Equal("1.234,50", ElementTextResolver.FormatPrice(1234.5m));

    [Fact]
    public void Preco_de_atacado_sai_com_o_prefixo_e_some_no_produto_sem_atacado()
    {
        var element = Documents.Text(ElementKind.WholesalePrice, new RectMm(2, 2, 30, 5));
        element.Prefix = "Atacado R$ ";

        Assert.Equal("Atacado R$ 1.234,50", ElementTextResolver.GetText(element, Documents.Shirt with { WholesalePrice = 1234.5m }));
        Assert.Empty(ElementTextResolver.GetText(element, Documents.Shirt with { WholesalePrice = null }));
        Assert.Equal("Atacado R$ 0,00", ElementTextResolver.GetPlaceholder(element));
        var product = new Product { Name = "Blusa", Price = 35m, Family = new ProductFamily { Name = "Blusa", WholesalePrice = 30m } };
        Assert.Equal((35m, 30m), (LabelContent.FromProduct(product).Price, LabelContent.FromProduct(product).WholesalePrice));
    }

    [Fact]
    public void Documento_gravado_em_JSON_volta_identico()
    {
        var original = Documents.Simple(
            new CompositionSettings { Count = 2, ContentMode = ContentMode.Individual, SideMarginMm = 1 },
            Documents.Shirt,
            Documents.Pants) with { Orientation = LabelOrientation.Rotated180 };
        original.Elements[0].Prefix = "Produto: ";
        original.Elements[2].BarcodeModuleMm = 0.25;

        var json = LabelDocumentSerializer.Serialize(original);
        var copy = LabelDocumentSerializer.TryDeserialize(json)!;

        Assert.Equal(json, LabelDocumentSerializer.Serialize(copy));
        Assert.Equal(original.Contents, copy.Contents);
        Assert.Equal(original.Elements.Select(element => element.Bounds), copy.Elements.Select(element => element.Bounds));
        Assert.Contains("básica", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"Elements\":null}")]
    [InlineData("{\"Orientation\":\"Torta\"}")]
    public void JSON_invalido_e_ignorado_sem_excecao(string? json) => Assert.Null(LabelDocumentSerializer.TryDeserialize(json));

    [Fact]
    public void Preferencias_sao_gravadas_e_lidas_sem_perda()
    {
        var settings = new AppSettings
        {
            Theme = AppTheme.Dark,
            Unit = LengthUnit.Centimeter,
            DefaultLabelSize = new SizeMm(33.5, 22),
            DefaultMarginMm = 0.75,
            DefaultStoreName = "Loja; Exemplo x 2",
            ReviewBeforePrinting = false,
            ShowGrid = true,
            CustomSizes = [new CustomLabelSize(new SizeMm(45.5, 20), 2), new CustomLabelSize(new SizeMm(80, 60), 1)],
            Store = new StoreSettings
            {
                TradeName = "Sol; e Mar",
                Document = "11222333000181",
                LogoId = 7,
                MaxDiscountPercent = 12.5m,
                AllowsNegativeStock = true,
                GeneratesBarcodes = false,
                PaymentMethods = [PaymentMethod.Cash, PaymentMethod.Pix],
                BackupFolder = @"E:\Cópias",
                BackupFrequency = BackupFrequency.Weekly,
                BackupsToKeep = 30,
                EmployeePermissions = [AccessRight.RegisterSales, AccessRight.ViewReports],
                LockAfterMinutes = 10,
            },
        };
        var restored = AppSettingsMapper.FromValues(AppSettingsMapper.ToValues(settings));
        Assert.Equal(settings.CustomSizes, restored.CustomSizes);
        Assert.Equal(settings.Store.PaymentMethods, restored.Store.PaymentMethods);
        Assert.Equal(settings.Store.EmployeePermissions, restored.Store.EmployeePermissions);
        Assert.Equal(
            settings.Store with { PaymentMethods = restored.Store.PaymentMethods, EmployeePermissions = restored.Store.EmployeePermissions },
            restored.Store);
        Assert.Equal(settings with { CustomSizes = restored.CustomSizes, Store = restored.Store }, restored);
    }

    [Fact]
    public void Preferencias_ausentes_ou_corrompidas_voltam_ao_padrao()
    {
        var restored = AppSettingsMapper.FromValues(new Dictionary<string, string>
        {
            ["Appearance.Theme"] = "Roxo",
            ["Defaults.LabelWidthMm"] = "NaN",
            ["Defaults.MarginMm"] = "-5",
            ["Printing.ReviewBeforePrinting"] = "talvez",
            ["Editor.CustomSizes"] = "lixo;10x;50x30x9;40x20x2",
            ["Sales.MaxDiscountPercent"] = "101",
            ["Sales.PaymentMethods"] = "Fiado;;999",
            ["Backup.Keep"] = "0",
            ["Users.EmployeePermissions"] = "ManageUsers;Voar;RegisterSales;RegisterSales",
            ["Users.LockAfterMinutes"] = "9999",
            ["Settings.Revision"] = "2",
        });
        var defaults = new AppSettings();
        Assert.Equal(defaults.Theme, restored.Theme);
        Assert.Equal(defaults.DefaultLabelSize, restored.DefaultLabelSize);
        Assert.Equal(defaults.DefaultMarginMm, restored.DefaultMarginMm);
        Assert.Equal(defaults.ReviewBeforePrinting, restored.ReviewBeforePrinting);
        Assert.Equal(new CustomLabelSize(new SizeMm(40, 20), 2), Assert.Single(restored.CustomSizes));
        Assert.Equal(StoreSettings.DefaultMaxDiscountPercent, restored.Store.MaxDiscountPercent);
        Assert.Equal(Enum.GetValues<PaymentMethod>(), restored.Store.PaymentMethods);
        Assert.Equal(1, restored.Store.BackupsToKeep);
        Assert.Equal([AccessRight.RegisterSales], restored.Store.EmployeePermissions);
        Assert.Equal(StoreSettings.MaxLockAfterMinutes, restored.Store.LockAfterMinutes);
        Assert.Empty(AppSettingsMapper.FromValues(new Dictionary<string, string> { ["Users.EmployeePermissions"] = "" }).Store.EmployeePermissions);
        Assert.Equal(new StoreSettings().EmployeePermissions, AppSettingsMapper.FromValues(new Dictionary<string, string>()).Store.EmployeePermissions);
    }

    [Fact]
    public void Preferencias_antigas_ganham_o_carne_e_o_caixa()
    {
        var old = AppSettingsMapper.FromValues(new Dictionary<string, string>
        {
            ["Sales.PaymentMethods"] = "Cash;Pix",
            ["Users.EmployeePermissions"] = "RegisterSales;ManageCustomers",
        });
        Assert.Equal(
            [PaymentMethod.Cash, PaymentMethod.Pix, PaymentMethod.Carne, PaymentMethod.Cheque, PaymentMethod.StoreTab],
            old.Store.PaymentMethods);
        Assert.Equal([AccessRight.RegisterSales, AccessRight.ManageCustomers, AccessRight.OperateCashRegister], old.Store.EmployeePermissions);
        Assert.False(old.Store.RequiresOpenCashRegister);

        // Quem não vendia continua sem abrir o caixa, e o que foi gravado depois da mudança é lido como está.
        Assert.Equal(
            [AccessRight.StockEntries],
            AppSettingsMapper.FromValues(new Dictionary<string, string> { ["Users.EmployeePermissions"] = "StockEntries" }).Store.EmployeePermissions);
        var current = AppSettingsMapper.FromValues(AppSettingsMapper.ToValues(old with
        {
            Store = old.Store with { PaymentMethods = [PaymentMethod.Pix], EmployeePermissions = [AccessRight.RegisterSales], RequiresOpenCashRegister = true },
        }));
        Assert.Equal([PaymentMethod.Pix], current.Store.PaymentMethods);
        Assert.Equal([AccessRight.RegisterSales], current.Store.EmployeePermissions);
        Assert.True(current.Store.RequiresOpenCashRegister);
    }

    [Fact]
    public void Nome_da_copia_respeita_o_tamanho_maximo()
    {
        Assert.Equal("Camiseta (cópia)", CopyName.Create("Camiseta", 40));
        Assert.Equal(40, CopyName.Create(new string('a', 60), 40).Length);
        Assert.Equal("Modelo 3", CopyName.WithNumber("Modelo", 3, 40));
    }
}
