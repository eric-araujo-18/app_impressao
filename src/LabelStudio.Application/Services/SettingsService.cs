using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;

namespace LabelStudio.Application.Services;

/// <summary>Preferências em memória, gravadas no banco a cada alteração.</summary>
public interface ISettingsService
{
    AppSettings Current { get; }

    /// <summary>Disparado depois de cada alteração.</summary>
    event EventHandler? Changed;

    Task LoadAsync(CancellationToken cancellationToken = default);

    Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ISettingsService"/>
public sealed class SettingsService(IApplicationSettingRepository repository) : ISettingsService, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public event EventHandler? Changed;

    public AppSettings Current { get; private set; } = new();

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Current = AppSettingsMapper.FromValues(await repository.GetAllAsync(cancellationToken));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        var updated = change(Current);
        if (updated == Current)
        {
            return;
        }

        Current = updated;
        Changed?.Invoke(this, EventArgs.Empty);

        // As gravações são serializadas para que a última alteração seja sempre a que permanece no banco.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await repository.SaveAsync(AppSettingsMapper.ToValues(Current), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
