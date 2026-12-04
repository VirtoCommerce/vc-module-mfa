using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VirtoCommerce.MFA.Core;
using VirtoCommerce.MFA.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.Platform.Core.Security.Events;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.StoreModule.Core.Services;
using MfaModuleSettings = VirtoCommerce.MFA.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.MFA.Data.Handlers;

public class EnableMfaForNewUserEventHandler(IStoreService storeService, IMfaModeService modeService, ILogger<EnableMfaForNewUserEventHandler> logger)
    : IEventHandler<UserChangedEvent>
{
    public virtual async Task Handle(UserChangedEvent message)
    {
        var newUsers = message.ChangedEntries
            ?.Where(x => x.EntryState == EntryState.Added && !string.IsNullOrEmpty(x.NewEntry?.Id) && !string.IsNullOrEmpty(x.NewEntry.StoreId))
            .Select(x => x.NewEntry)
            .ToList() ?? [];

        foreach (var user in newUsers)
        {
            try
            {
                if (await IsEnabledForNewUsersAsync(user.StoreId))
                {
                    await modeService.SetUserModeAsync(user.Id, ModuleConstants.Modes.Enabled);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to enable MFA by default for the new user {UserId} of the store {StoreId}", user.Id, user.StoreId);
            }
        }
    }

    protected virtual async Task<bool> IsEnabledForNewUsersAsync(string storeId)
    {
        var store = await storeService.GetNoCloneAsync(storeId);
        if (store == null)
        {
            return false;
        }

        return store.Settings.GetValue<string>(MfaModuleSettings.StoreMode) == ModuleConstants.StoreModes.CustomerChoice &&
               store.Settings.GetValue<bool>(MfaModuleSettings.EnableForNewUsers);
    }
}
