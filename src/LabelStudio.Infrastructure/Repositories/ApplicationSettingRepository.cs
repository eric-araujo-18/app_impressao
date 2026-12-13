using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IApplicationSettingRepository"/>
public sealed class ApplicationSettingRepository(IDbContextFactory<LabelStudioDbContext> contexts, TimeProvider clock)
    : IApplicationSettingRepository
{
    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.ApplicationSettings
            .AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
    }

    public async Task SaveAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var stored = await context.ApplicationSettings.ToDictionaryAsync(setting => setting.Key, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var (key, value) in values)
        {
            if (!stored.TryGetValue(key, out var setting))
            {
                context.Add(new ApplicationSetting { Key = key, Value = value, UpdatedAtUtc = now });
            }
            else if (setting.Value != value)
            {
                setting.Value = value;
                setting.UpdatedAtUtc = now;
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
