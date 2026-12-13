namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Acesso às preferências do aplicativo.</summary>
public interface IApplicationSettingRepository
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);
}
