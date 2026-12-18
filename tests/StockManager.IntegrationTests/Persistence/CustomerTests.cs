using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Cadastro, pesquisa e remoção de clientes.</summary>
public sealed class CustomerTests : StoreTest
{
    private static Customer Ana => new()
    {
        Name = "Ana Conceição",
        Document = "529.982.247-25",
        Phone = "(85) 3222-1234",
        WhatsApp = "(85) 99876-5432",
        Email = "ana@exemplo.com.br",
        City = "Fortaleza",
        State = "CE",
        Notes = "Prefere manhã",
    };

    private async Task<Customer> AddAsync(Customer customer)
    {
        var result = await Customers.SaveAsync(customer, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private async Task<IReadOnlyList<string>> SearchAsync(string? text) =>
        [.. (await Customers.SearchAsync(text, PageRequest.All, Token)).Items.Select(customer => customer.Name)];

    [Fact]
    public async Task Pesquisa_por_nome_documento_telefone_e_whatsapp_com_ou_sem_pontuacao()
    {
        await AddAsync(Ana);
        await AddAsync(new Customer { Name = "Bruno", Kind = CustomerKind.Company, Document = "12.ABC.345/01DE-35" });
        foreach (var text in new[] { "conceicao", "52998224725", "529.982", "8532221234", "(85) 3222", "99876-5432", "85998765432" })
        {
            Assert.Equal(["Ana Conceição"], await SearchAsync(text));
        }

        Assert.Equal(["Bruno"], await SearchAsync("12.abc.345/01de-35"));
        Assert.Equal(["Bruno"], await SearchAsync("12ABC34501DE35"));
        Assert.Equal(["Ana Conceição", "Bruno"], await SearchAsync(null));
    }

    [Fact]
    public async Task Documento_repetido_e_recusado_e_vazio_pode_repetir()
    {
        var ana = await AddAsync(Ana);
        await AddAsync(new Customer { Name = "Sem documento 1" });
        await AddAsync(new Customer { Name = "Sem documento 2" });
        var refused = await Customers.SaveAsync(new Customer { Name = "Outra", Document = "52998224725" }, Token);
        Assert.Equal("customer.document.duplicate", refused.Issues[0].Code);
        Assert.Contains("Ana Conceição", refused.ErrorMessage, StringComparison.Ordinal);

        ana.Name = "Ana Maria";
        Assert.Equal("Ana Maria", (await AddAsync(ana)).Name);
        Assert.Equal(3, (await SearchAsync(null)).Count);
    }

    [Fact]
    public async Task Cliente_sem_vendas_e_apagado_por_completo()
    {
        var ana = await AddAsync(Ana);
        Assert.True(await Customers.DeleteAsync(ana.Id, Token));
        Assert.Null(await Customers.FindAsync(ana.Id, Token));
    }

    [Fact]
    public async Task Cliente_com_vendas_perde_os_dados_pessoais_e_a_venda_continua()
    {
        var ana = await AddAsync(Ana);
        var product = await AddProductAsync("Boné", 50);
        var sale = await SellAsync(CreateDraft((product, 1)) with { CustomerId = ana.Id });
        Assert.Equal("Ana Conceição", sale.CustomerName);

        Assert.False(await Customers.DeleteAsync(ana.Id, Token));
        sale = (await Sales.FindAsync(sale.Id, Token))!;
        Assert.Equal((Customer.AnonymousName, 50m, true), (sale.CustomerName, sale.Total, sale.Customer!.IsAnonymized));
        Assert.Empty(await SearchAsync(null));
        Assert.Empty((await Sales.SearchAsync(new SaleFilter { Text = "conceicao" }, PageRequest.All, Token)).Items);
        Assert.Single((await Sales.SearchAsync(new SaleFilter { Text = "000001" }, PageRequest.All, Token)).Items);
        Assert.Single((await Sales.SearchAsync(new SaleFilter { Text = "cliente removido" }, PageRequest.All, Token)).Items);

        // Nem nas colunas auxiliares de pesquisa sobra algo que o identifique.
        await using var context = await OpenDatabaseAsync();
        var texts = await context.Database
            .SqlQueryRaw<string>("SELECT \"SearchText\" AS \"Value\" FROM \"Customers\" UNION ALL SELECT \"SearchText\" FROM \"Sales\"")
            .ToListAsync(Token);
        Assert.Equal(2, texts.Count);
        Assert.All(texts, text => Assert.DoesNotContain("CONCEICAO", text, StringComparison.Ordinal));

        Assert.Equal("customer.missing", (await Customers.SaveAsync(ana, Token)).Issues[0].Code);
        Assert.Equal("sale.customer.missing", (await Sales.RegisterAsync(CreateDraft((product, 1)) with { CustomerId = ana.Id }, Token)).Issues[0].Code);
        Assert.True((await Customers.SaveAsync(Ana, Token)).Succeeded);
    }

    [Fact]
    public async Task Historico_do_cliente_soma_as_vendas_dele()
    {
        var ana = await AddAsync(Ana);
        var product = await AddProductAsync("Boné", 50);
        await SellAsync(CreateDraft((product, 1)) with { CustomerId = ana.Id });
        Clock.Now = Clock.Now.AddDays(1);
        var pending = CreateDraft((product, 2)) with { CustomerId = ana.Id };
        pending.Payments[0].ReceivedAmount = 30;
        await SellAsync(pending);
        await SellAsync(CreateDraft((product, 3)));

        var filter = new SaleFilter { CustomerId = ana.Id };
        Assert.Equal(2, (await Sales.SearchAsync(filter, PageRequest.All, Token)).TotalCount);
        Assert.Equal(new SaleSummary(2, 150, 80, 70, 0, Clock.Now.UtcDateTime), await Sales.SummarizeAsync(filter, Token));
    }
}
