using System.Collections;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;

namespace StockManager.Desktop.ViewModels;

/// <summary>O que a tabela e a tela precisam saber de uma lista, qualquer que seja o tipo dos registros.</summary>
public interface IListPage
{
    /// <summary>Pede à tela que leve o foco à pesquisa.</summary>
    event EventHandler? SearchFocusRequested;

    /// <summary>Pede à tabela que marque estas linhas, para que recarregar a lista não desfaça a seleção.</summary>
    event EventHandler<IReadOnlyList<object>>? SelectionRequested;

    /// <summary>Recebe a seleção da tabela, que o WPF não permite vincular diretamente.</summary>
    void SetSelection(IList selected);
}

/// <summary>Nome dos registros de uma lista, para os textos de contagem.</summary>
public sealed record ListNoun(string Singular, string Plural, bool IsFeminine = false)
{
    public string Count(int count) => count == 1 ? $"1 {Singular}" : $"{count:N0} {Plural}";

    public string Selected(int count)
    {
        var ending = IsFeminine ? "a" : "o";
        return count switch
        {
            0 => string.Empty,
            1 => $"1 selecionad{ending}",
            _ => $"{count:N0} selecionad{ending}s",
        };
    }
}

/// <summary>Base das telas de lista: pesquisa, páginas, seleção e as situações em que não há o que mostrar.</summary>
public abstract partial class ListPageViewModel<T> : StorePageViewModel, IListPage
    where T : class
{
    private int _request;
    private bool _isResetting;

    protected ListPageViewModel(PageServices services, ListNoun noun, int pageSize = PageRequest.DefaultSize)
        : base(services)
    {
        Noun = noun;
        Pager = new Pager(Refresh, pageSize);
    }

    public event EventHandler? SearchFocusRequested;

    public event EventHandler<IReadOnlyList<object>>? SelectionRequested;

    public ObservableCollection<T> Items { get; } = [];

    public Pager Pager { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Não há nenhum registro: a tela convida a cadastrar o primeiro, em vez de mostrar uma tabela vazia.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>Há registros, mas nenhum atende à pesquisa e aos filtros.</summary>
    [ObservableProperty]
    public partial bool HasNoMatches { get; private set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Selected), nameof(HasSelection), nameof(HasOneSelected), nameof(SelectionText))]
    public partial IReadOnlyList<T> Selection { get; private set; } = [];

    /// <summary>O registro escolhido, quando é um só.</summary>
    public T? Selected => Selection is [var only] ? only : null;

    public bool HasSelection => Selection.Count > 0;

    public bool HasOneSelected => Selection.Count == 1;

    public string SelectionText => Noun.Selected(Selection.Count);

    protected ListNoun Noun { get; }

    /// <summary>Verdadeiro quando há algum filtro além do texto, diferente do que a tela mostra ao abrir.</summary>
    protected virtual bool HasFilters => false;

    /// <summary>Comandos cuja disponibilidade depende da seleção.</summary>
    protected virtual IReadOnlyList<IRelayCommand> SelectionCommands => [];

    public void SetSelection(IList selected) => Selection = [.. selected.OfType<T>()];

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return base.HandleShortcut(key, modifiers);
    }

    protected abstract Task<PagedResult<T>> FetchAsync(PageRequest page);

    /// <summary>Identificador do registro, que continua o mesmo quando a lista é relida.</summary>
    protected abstract object GetKey(T item);

    /// <summary>Sem nada na lista e sem filtros: diz se existem registros que os filtros iniciais escondem.</summary>
    protected virtual Task<bool> HasHiddenItemsAsync() => Task.FromResult(false);

    /// <summary>Chamado depois que a lista é atualizada.</summary>
    protected virtual Task OnLoadedAsync() => Task.CompletedTask;

    protected virtual void OnSelectionUpdated()
    {
    }

    /// <summary>Desmarca tudo, também na tabela.</summary>
    protected void ClearSelection()
    {
        Selection = [];
        SelectionRequested?.Invoke(this, Selection);
    }

    /// <summary>Volta os filtros da tela ao estado inicial.</summary>
    protected virtual void ResetFilters()
    {
    }

    /// <summary>Pesquisa de novo, a partir da primeira página. Chame sempre que um filtro mudar.</summary>
    protected void ApplyFilters()
    {
        if (_isResetting)
        {
            return;
        }

        Pager.Reset();

        // Uma tela escondida relê tudo ao ser exibida. Reler antes só gastaria tempo e, nos construtores, que escolhem os filtros
        // iniciais, encontraria campos ainda sem valor.
        if (IsActive)
        {
            Refresh();
        }
    }

    /// <summary>Muda vários filtros de uma vez, com uma única pesquisa no fim.</summary>
    protected void ChangeFilters(Action change)
    {
        _isResetting = true;
        change();
        _isResetting = false;
        ApplyFilters();
    }

    protected override async Task LoadAsync()
    {
        var request = ++_request;
        var found = await FetchAsync(Pager.Request);
        if (request != _request)
        {
            // Já há uma pesquisa mais nova a caminho.
            return;
        }

        if (!Pager.Update(found.TotalCount))
        {
            await LoadAsync();
            return;
        }

        var isFiltered = SearchText.Length > 0 || HasFilters || (found.TotalCount == 0 && await HasHiddenItemsAsync());
        var selected = Selection.Select(GetKey).ToHashSet();
        Items.Clear();
        foreach (var item in found.Items)
        {
            Items.Add(item);
        }

        IsEmpty = found.TotalCount == 0 && !isFiltered;
        HasNoMatches = found.TotalCount == 0 && isFiltered;
        CountText = Noun.Count(found.TotalCount);
        Selection = [.. Items.Where(item => selected.Contains(GetKey(item)))];
        SelectionRequested?.Invoke(this, Selection);
        await OnLoadedAsync();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    partial void OnSelectionChanged(IReadOnlyList<T> value)
    {
        foreach (var command in SelectionCommands)
        {
            command.NotifyCanExecuteChanged();
        }

        OnSelectionUpdated();
    }

    [RelayCommand]
    private void ClearFilters() => ChangeFilters(() =>
    {
        SearchText = string.Empty;
        ResetFilters();
    });
}
