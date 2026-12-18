using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Produto da lista de pesquisa.</summary>
public sealed record ProductMatch(Product Product, DateOnly Today)
{
    public string Name => Product.FullName;

    public string Code => Product.Barcode.Length > 0 ? Product.Barcode : Product.Code;

    /// <summary>Preço de varejo que vale hoje, com a promoção quando há.</summary>
    public string Price => BrazilianFormat.Money(Product.Family?.GetPrice(Product, Today) ?? Product.Price);

    public string Wholesale => BrazilianFormat.Money(Product.Family?.WholesalePrice);

    public string Stock => BrazilianFormat.Quantity(Product.Stock);

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Name}, {Price}, {Stock} em estoque";
}

/// <summary>
/// Pesquisa de produtos do caixa e das etiquetas. O leitor de código de barras digita o código e tecla Enter: o código exato, ou um só
/// produto encontrado, decide sozinho; com vários, a lista recebe o foco para a escolha.
/// </summary>
public sealed partial class ProductFinder(ICatalogService catalog, Func<DateOnly> today) : ObservableObject
{
    private const int MatchCount = 50;
    private const string NotFound = "Nenhum produto ativo com esse nome ou código.";

    private int _search;

    /// <summary>Pede à tela que leve o foco à lista de encontrados, quando a pesquisa não decidiu sozinha.</summary>
    public event EventHandler? MatchesFocusRequested;

    /// <summary>Produtos ativos que atendem à pesquisa; sem pesquisa, os primeiros em ordem alfabética.</summary>
    public ObservableCollection<ProductMatch> Matches { get; } = [];

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProductMatch? Selected { get; set; }

    /// <summary>Resultado da última pesquisa ou o motivo de um produto não ter entrado.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    /// <summary>Produto do texto digitado: o do código exato, o único encontrado ou, sem texto, o escolhido na lista.</summary>
    /// <returns>Nulo quando a pesquisa encontrou vários, e então a lista recebe o foco, ou quando não encontrou nenhum.</returns>
    public async Task<Product?> FindTypedAsync()
    {
        var text = Query.Trim();
        if (text.Length == 0)
        {
            return Selected?.Product;
        }

        if (await catalog.FindByCodeAsync(text) is { } exact)
        {
            return exact;
        }

        await SearchAsync(text);
        if (Matches.Count == 1)
        {
            return Matches[0].Product;
        }

        if (Matches.Count > 1)
        {
            MatchesFocusRequested?.Invoke(this, EventArgs.Empty);
        }

        return null;
    }

    /// <summary>Relê a lista, como quando os dados mudam.</summary>
    public Task RefreshAsync() => SearchAsync(Query.Trim());

    /// <summary>Volta a pesquisa ao começo, pronta para o próximo produto.</summary>
    /// <param name="message">Aviso sobre o produto que acabou de entrar; vazio quando não há.</param>
    public void Reset(string message = "")
    {
        Query = string.Empty;
        Message = message;
    }

    private async Task SearchAsync(string text)
    {
        var request = ++_search;
        var found = await catalog.SearchVariationsAsync(new CatalogFilter { Text = text, IsActive = true }, new PageRequest(0, MatchCount));
        if (request != _search)
        {
            return;
        }

        var selected = Selected?.Product.Id;
        var day = today();
        Matches.Clear();
        foreach (var product in found.Items)
        {
            Matches.Add(new ProductMatch(product, day));
        }

        Selected = Matches.FirstOrDefault(match => match.Product.Id == selected) ?? (text.Length > 0 ? Matches.FirstOrDefault() : null);
        if (text.Length > 0 || Message.StartsWith(NotFound, StringComparison.Ordinal))
        {
            Message = found.TotalCount == 0 ? NotFound : string.Empty;
        }
    }

    partial void OnQueryChanged(string value) => Search(value.Trim());

    private async void Search(string text)
    {
        try
        {
            await SearchAsync(text);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Message = "Não foi possível pesquisar os produtos. Tente de novo.";
        }
    }
}
