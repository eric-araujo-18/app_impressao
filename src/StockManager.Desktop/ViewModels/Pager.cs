using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Página atual de uma lista longa.</summary>
/// <param name="changed">Chamado quando o usuário troca de página.</param>
/// <param name="size">Registros por página.</param>
public sealed partial class Pager(Action changed, int size = PageRequest.DefaultSize) : ObservableObject
{
    private int _index;
    private int _total;

    public PageRequest Request => new(_index, size);

    public bool HasSeveralPages => _total > size;

    /// <summary>Trecho mostrado, como "51–100 de 132".</summary>
    public string Text => _total == 0
        ? string.Empty
        : $"{(_index * size) + 1:N0}–{Math.Min(_total, (_index + 1) * size):N0} de {_total:N0}";

    private bool HasPrevious => _index > 0;

    private bool HasNext => (_index + 1) * size < _total;

    /// <summary>Volta ao começo, porque a pesquisa ou um filtro mudou.</summary>
    public void Reset() => _index = 0;

    /// <summary>Recebe o total encontrado.</summary>
    /// <returns>Falso quando a página atual deixou de existir e é preciso ler de novo, a partir da última.</returns>
    public bool Update(int total)
    {
        _total = total;
        var last = Math.Max(0, (total - 1) / size);
        var exists = _index <= last;
        _index = Math.Min(_index, last);
        OnPropertyChanged(string.Empty);
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        return exists;
    }

    [RelayCommand(CanExecute = nameof(HasPrevious))]
    private void Previous() => Move(-1);

    [RelayCommand(CanExecute = nameof(HasNext))]
    private void Next() => Move(1);

    private void Move(int step)
    {
        _index += step;
        changed();
    }
}
