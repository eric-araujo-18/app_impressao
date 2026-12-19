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
    private readonly Lock _pendingGate = new();
    private Dictionary<string, string> _pending = [];

    public event EventHandler? Changed;

    public AppSettings Current { get; private set; } = new();

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var stored = await repository.GetAllAsync(cancellationToken);
        Current = AppSettingsMapper.FromValues(stored);
        if (AppSettingsMapper.Upgrade(stored, Current) is { Count: > 0 } upgrade)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                await repository.SaveAsync(upgrade, cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }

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

        KeepChanges(AppSettingsMapper.ToValues(Current), AppSettingsMapper.ToValues(updated));
        Current = updated;
        Changed?.Invoke(this, EventArgs.Empty);

        // As gravações são serializadas para que a última alteração seja sempre a que permanece no banco.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var changes = TakeChanges();
            if (changes.Count > 0)
            {
                await repository.SaveAsync(changes, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Só o que mudou é gravado: regravar tudo desfaria o que o outro aplicativo alterou nesse meio-tempo.</summary>
    private void KeepChanges(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        lock (_pendingGate)
        {
            foreach (var (key, value) in after.Where(setting => before.GetValueOrDefault(setting.Key) != setting.Value))
            {
                _pending[key] = value;
            }
        }
    }

    private Dictionary<string, string> TakeChanges()
    {
        lock (_pendingGate)
        {
            var changes = _pending;
            _pending = [];
            return changes;
        }
    }
}
