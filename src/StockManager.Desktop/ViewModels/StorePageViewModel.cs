using System.Windows.Input;
using LabelStudio.Application.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Serviços de interface que quase toda tela usa.</summary>
public sealed record PageServices(
    StoreEvents Store,
    DialogService Dialogs,
    NotificationService Notifications,
    NavigationService Navigation,
    IFilePicker Files,
    ErrorReporter Errors,
    AccessGuard Guard,
    AccessControl Access);

/// <summary>Base das telas: cada uma relê os dados ao ser exibida e sempre que eles mudam, aqui ou no LabelStudio.</summary>
public abstract class StorePageViewModel : PageViewModel
{
    protected StorePageViewModel(PageServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        Services = services;
        services.Store.Changed += (_, _) =>
        {
            // As telas escondidas releem tudo quando voltam a ser exibidas.
            if (IsActive)
            {
                Refresh();
            }
        };
        services.Access.Changed += (_, _) =>
        {
            // Quem entra pode ter outras permissões: a tela à vista é gerada de novo para ele.
            if (ReloadsForEachUser && IsActive && services.Access.User is not null)
            {
                Refresh();
            }
        };
    }

    protected PageServices Services { get; }

    /// <summary>Verdadeiro nas telas cujo conteúdo depende das permissões de quem está usando, como valores de vendas.</summary>
    protected virtual bool ReloadsForEachUser => false;

    public override Task ActivateAsync() => LoadAsync();

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key != Key.F5 || modifiers != ModifierKeys.None)
        {
            return false;
        }

        Refresh();
        return true;
    }

    protected abstract Task LoadAsync();

    /// <summary>Relê os dados sem que ninguém precise esperar; uma falha é avisada como qualquer outra.</summary>
    protected async void Refresh()
    {
        try
        {
            await LoadAsync();
        }
        catch (Exception exception)
        {
            Services.Errors.Report(exception, $"Falha ao atualizar a tela {GetType().Name}.");
        }
    }
}
