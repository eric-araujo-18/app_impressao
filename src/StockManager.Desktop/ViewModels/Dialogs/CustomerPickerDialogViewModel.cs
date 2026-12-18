using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Escolha do cliente de uma venda, com a opção de cadastrar um novo.</summary>
/// <param name="customers">Clientes.</param>
/// <param name="create">Abre o cadastro e devolve o cliente criado.</param>
public sealed partial class CustomerPickerDialogViewModel(ICustomerService customers, Func<Task<Customer?>> create) : DialogViewModel<Customer>
{
    private const int ResultCount = 30;
    private int _request;

    public override string Title => "Escolher cliente";

    public override double Width => 620;

    public override ICommand AcceptCommand => ChooseCommand;

    public ObservableCollection<CustomerRow> Results { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChooseCommand))]
    public partial CustomerRow? Selected { get; set; }

    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    private bool HasSelection => Selected is not null;

    /// <summary>Mostra os clientes que atendem à pesquisa.</summary>
    public async Task SearchAsync()
    {
        var request = ++_request;
        var found = await customers.SearchAsync(SearchText, new PageRequest(0, ResultCount));
        if (request != _request)
        {
            return;
        }

        Results.Clear();
        foreach (var customer in found.Items)
        {
            Results.Add(new CustomerRow(customer));
        }

        Selected = Results.Count > 0 ? Results[0] : null;
        Message = found.TotalCount switch
        {
            0 when SearchText.Length > 0 => "Nenhum cliente encontrado. Confira o que foi digitado ou cadastre o cliente.",
            0 => "Ainda não há clientes cadastrados.",
            > ResultCount => $"Mostrando {ResultCount} de {found.TotalCount:N0}. Digite mais para encontrar o cliente.",
            _ => string.Empty,
        };
    }

    partial void OnSearchTextChanged(string value) => Search();

    private async void Search()
    {
        try
        {
            await SearchAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Message = "Não foi possível pesquisar os clientes. Tente de novo.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Choose() => Close(Selected!.Customer);

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (await create() is { } customer)
        {
            Close(customer);
        }
    }
}
