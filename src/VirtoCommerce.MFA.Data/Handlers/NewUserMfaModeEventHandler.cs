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

public class NewUserMfaModeEventHandler(
    IStoreService storeService,
    ISettingsManager settingsManager,
    IMfaModeService modeService,
    ILogger<NewUserMfaModeEventHandler> logger)
    : IEventHandler<UserChangedEvent>
{
    public virtual async Task Handle(UserChangedEvent message)
    {
        var newUsers = message.ChangedEntries
            ?.Where(x => x.EntryState == EntryState.Added && !string.IsNullOrEmpty(x.NewEntry?.Id))
            .Select(x => x.NewEntry)
            .ToList() ?? [];

        foreach (var user in newUsers)
        {
            try
            {
                var mode = await GetNewUserModeAsync(user.StoreId);
                if (mode != ModuleConstants.Modes.Off)
                {
                    await modeService.SetUserModeAsync(user.Id, mode);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to set the default MFA mode for the new user {UserId} of the store {StoreId}", user.Id, user.StoreId);
            }
        }
    }

    protected virtual async Task<string> GetNewUserModeAsync(string storeId)
    {
        var storeNewUserMode = await GetStoreNewUserModeAsync(storeId);
        if (!ModuleConstants.StoreModes.UseGlobalSetting.EqualsIgnoreCase(storeNewUserMode))
        {
            var storeMode = FindMode(storeNewUserMode, MfaModuleSettings.StoreNewUserMode.Name);
            if (storeMode != null)
            {
                return storeMode;
            }
        }

        var globalNewUserMode = await settingsManager.GetValueAsync<string>(MfaModuleSettings.NewUserMode);

        return FindMode(globalNewUserMode, MfaModuleSettings.NewUserMode.Name) ?? ModuleConstants.Modes.Off;
    }

    private async Task<string> GetStoreNewUserModeAsync(string storeId)
    {
        if (string.IsNullOrEmpty(storeId))
        {
            return null;
        }

        var store = await storeService.GetNoCloneAsync(storeId);

        return store?.Settings.GetValue<string>(MfaModuleSettings.StoreNewUserMode);
    }

    // The platform does not check a setting value against its allowed values, so an API call or a configuration override can store anything.
    private string FindMode(string value, string settingName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        var mode = ModuleConstants.Modes.AllModes.FirstOrDefault(x => x.EqualsIgnoreCase(value));
        if (mode is null)
        {
            logger.LogWarning("The setting {SettingName} has the unknown value {SettingValue}; it is ignored when a new user gets the default MFA mode", settingName, value);
        }

        return mode;
    }
}
