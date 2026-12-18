using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Presentation.ViewModels.Dialogs;

namespace LabelStudio.Presentation.Services;

/// <summary>
/// Confere a permissão antes de uma ação da interface. Quem não a tem pode pedir a alguém que tenha: essa pessoa digita o próprio
/// usuário e senha, e a ação, com as janelas que ela abrir, é feita e registrada em nome dos dois.
/// </summary>
public sealed class AccessGuard(AccessControl access, IUserService users, DialogService dialogs)
{
    /// <summary>Faz a ação se ela for permitida, pedindo autorização quando preciso.</summary>
    /// <param name="right">Permissão exigida.</param>
    /// <param name="action">O que a pessoa tentou fazer, para completar a frase "não tem permissão para…".</param>
    /// <param name="operation">A ação.</param>
    /// <returns>Falso quando ninguém autorizou e a ação não foi feita.</returns>
    public async Task<bool> RunAsync(AccessRight right, string action, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!await access.IsEnforcedAsync() || access.Has(right))
        {
            await operation();
            return true;
        }

        var dialog = new AuthorizationDialogViewModel(users, right, action, access.User?.Name);
        if (await dialogs.ShowAsync(dialog) is not { } authorizer)
        {
            return false;
        }

        using (access.Authorize(authorizer))
        {
            await operation();
        }

        return true;
    }

    /// <summary>Como o outro, para ações que devolvem um resultado.</summary>
    /// <returns>O resultado, ou o valor padrão quando ninguém autorizou.</returns>
    public async Task<T?> RunAsync<T>(AccessRight right, string action, Func<Task<T?>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var result = default(T);
        Func<Task> run = async () => { result = await operation(); };
        await RunAsync(right, action, run);
        return result;
    }
}
