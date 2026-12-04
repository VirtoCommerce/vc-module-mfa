using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VirtoCommerce.MFA.Core;
using VirtoCommerce.MFA.Core.Services;
using VirtoCommerce.MFA.Data.Handlers;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Events;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;
using MfaModuleSettings = VirtoCommerce.MFA.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.MFA.Tests.Services;

public class EnableMfaForNewUserEventHandlerTests
{
    [Theory]
    [InlineData(ModuleConstants.StoreModes.CustomerChoice, true, EntryState.Added, true)]
    [InlineData(ModuleConstants.StoreModes.CustomerChoice, false, EntryState.Added, false)]
    [InlineData(ModuleConstants.StoreModes.AdminManaged, true, EntryState.Added, false)]
    [InlineData(ModuleConstants.StoreModes.UseGlobalSetting, true, EntryState.Added, false)]
    [InlineData(ModuleConstants.StoreModes.CustomerChoice, true, EntryState.Modified, false)]
    public async Task Handle_Should_SetEnabledModeByStoreModeSettingAndEntryState(string storeMode, bool enableForNewUsers, EntryState state, bool expected)
    {
        // Arrange
        var modeService = new Mock<IMfaModeService>();
        var handler = new EnableMfaForNewUserEventHandler(CreateStoreService(storeMode, enableForNewUsers), modeService.Object, NullLogger<EnableMfaForNewUserEventHandler>.Instance);
        var user = new ApplicationUser { Id = "user-1", StoreId = "store-1" };
        var changedEvent = CreateEvent(state, user);

        // Act
        await handler.Handle(changedEvent);

        // Assert
        modeService.Verify(x => x.SetUserModeAsync("user-1", ModuleConstants.Modes.Enabled), expected ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task Handle_Should_DoNothing_When_NewUserHasNoStore()
    {
        // Arrange
        var modeService = new Mock<IMfaModeService>();
        var handler = new EnableMfaForNewUserEventHandler(CreateStoreService(ModuleConstants.StoreModes.CustomerChoice, true), modeService.Object, NullLogger<EnableMfaForNewUserEventHandler>.Instance);
        var changedEvent = CreateEvent(EntryState.Added, new ApplicationUser { Id = "user-1" });

        // Act
        await handler.Handle(changedEvent);

        // Assert
        modeService.Verify(x => x.SetUserModeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
    }

    [Fact]
    public async Task Handle_Should_DoNothing_When_StoreDoesNotExist()
    {
        // Arrange
        var modeService = new Mock<IMfaModeService>();
        var storeService = new Mock<IStoreService>();
        storeService.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), null, false)).ReturnsAsync([]);
        var handler = new EnableMfaForNewUserEventHandler(storeService.Object, modeService.Object, NullLogger<EnableMfaForNewUserEventHandler>.Instance);
        var changedEvent = CreateEvent(EntryState.Added, new ApplicationUser { Id = "user-1", StoreId = "unknown-store" });

        // Act
        await handler.Handle(changedEvent);

        // Assert
        modeService.Verify(x => x.SetUserModeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
    }

    [Fact]
    public async Task Handle_Should_ContinueWithNextUser_When_SettingModeFails()
    {
        // Arrange
        var modeService = new Mock<IMfaModeService>();
        modeService.Setup(x => x.SetUserModeAsync("user-1", It.IsAny<string>())).ThrowsAsync(new InvalidOperationException());
        var handler = new EnableMfaForNewUserEventHandler(CreateStoreService(ModuleConstants.StoreModes.CustomerChoice, true), modeService.Object, NullLogger<EnableMfaForNewUserEventHandler>.Instance);
        var user1 = new ApplicationUser { Id = "user-1", StoreId = "store-1" };
        var user2 = new ApplicationUser { Id = "user-2", StoreId = "store-1" };
        var changedEvent = new UserChangedEvent([new GenericChangedEntry<ApplicationUser>(user1, user1, EntryState.Added), new GenericChangedEntry<ApplicationUser>(user2, user2, EntryState.Added)]);

        // Act
        await handler.Handle(changedEvent);

        // Assert
        modeService.Verify(x => x.SetUserModeAsync("user-2", ModuleConstants.Modes.Enabled), Times.Once());
    }

    private static IStoreService CreateStoreService(string storeMode, bool enableForNewUsers)
    {
        var store = new Store
        {
            Id = "store-1",
            Settings =
            [
                new ObjectSettingEntry(MfaModuleSettings.StoreMode) { Value = storeMode },
                new ObjectSettingEntry(MfaModuleSettings.EnableForNewUsers) { Value = enableForNewUsers },
            ],
        };

        var storeService = new Mock<IStoreService>();
        storeService.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), null, false)).ReturnsAsync([store]);

        return storeService.Object;
    }

    private static UserChangedEvent CreateEvent(EntryState state, ApplicationUser user)
    {
        return new UserChangedEvent([new GenericChangedEntry<ApplicationUser>(user, user, state)]);
    }
}
