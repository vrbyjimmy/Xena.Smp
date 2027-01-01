// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Managers;

/// <summary>What each user has set for the own pages, with the keys of phoss-SMP.</summary>
public sealed class UserSettingsManager(SmpManagerServices services)
{
    /// <summary>Whether the texts of help are open (<c>true</c> or <c>false</c>).</summary>
    public const string ExtendedHelp = "smp.ui.extendedhelp.enabled";

    /// <summary>The value, or <c>null</c> when the user has not set it.</summary>
    public async Task<string?> GetAsync(string userId, string key, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.UserSettings.AsNoTracking().Where(s => s.UserId == userId && s.Key == key).Select(s => s.Value).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Sets the value.</summary>
    public async Task SetAsync(string userId, string key, string value, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var now = services.UtcNow;
        Task<int> UpdateAsync() => db.UserSettings.Where(s => s.UserId == userId && s.Key == key).ExecuteUpdateAsync(
            s => s.SetProperty(x => x.Value, value).SetProperty(x => x.LastModificationDateTime, now).SetProperty(x => x.LastModificationUserId, userId), cancellationToken);
        if (await UpdateAsync() == 0)
        {
            db.UserSettings.Add(new UserSettingRow { UserId = userId, Key = key, Value = value, LastModificationDateTime = now, LastModificationUserId = userId });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // another tab of the user has set it meanwhile
                await UpdateAsync();
            }
        }
    }
}
