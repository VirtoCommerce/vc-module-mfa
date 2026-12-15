using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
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
using Modes = VirtoCommerce.MFA.Core.ModuleConstants.Modes;
using StoreModes = VirtoCommerce.MFA.Core.ModuleConstants.StoreModes;

namespace VirtoCommerce.MFA.Tests.Services;

[Trait("Category", "Unit")]
public class NewUserMfaModeEventHandlerTests
{
    private const string StoreId = "store-1";
    private const string UserId = "user-1";

    private readonly Mock<IMfaModeService> _modeService = new();
    private readonly Mock<IStoreService> _storeService = new();
    private readonly Mock<ISettingsManager> _settingsManager = new();
    private readonly Mock<ILogger<NewUserMfaModeEventHandler>> _logger = new();

    [Theory]
    [InlineData(StoreModes.UseGlobalSetting, Modes.Off, null)]
    [InlineData(StoreModes.UseGlobalSetting, Modes.Enabled, Modes.Enabled)]
    [InlineData(StoreModes.UseGlobalSetting, Modes.Required, Modes.Required)]
    [InlineData(Modes.Required, Modes.Off, Modes.Required)]
    [InlineData(Modes.Enabled, Modes.Required, Modes.Enabled)]
    [InlineData(Modes.Off, Modes.Required, null)]
    [InlineData("required", Modes.Off, Modes.Required)]
    [InlineData("Requried", Modes.Required, Modes.Required)]
    [InlineData(StoreModes.UseGlobalSetting, "Requried", null)]
    public async Task Handle_Should_SetTheStoreModeOrElseTheGlobalOne(string storeNewUserMode, string globalNewUserMode, string expectedMode)
    {
        // Arrange
        SetupStore(StoreModes.AdminManaged, storeNewUserMode);
        SetupGlobalNewUserMode(globalNewUserMode);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Added, new ApplicationUser { Id = UserId, StoreId = StoreId }));

        // Assert
        VerifyModeSet(expectedMode);
    }

    [Theory]
    [InlineData(StoreModes.UseGlobalSetting)]
    [InlineData(StoreModes.Enabled)]
    [InlineData(StoreModes.Disabled)]
    [InlineData(StoreModes.AdminManaged)]
    [InlineData(StoreModes.CustomerChoice)]
    public async Task Handle_Should_SetTheMode_When_TheStoreHasAnyMfaMode(string storeMode)
    {
        // Arrange
        SetupStore(storeMode, Modes.Required);
        SetupGlobalNewUserMode(Modes.Off);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Added, new ApplicationUser { Id = UserId, StoreId = StoreId }));

        // Assert
        VerifyModeSet(Modes.Required);
    }

    [Fact]
    public async Task Handle_Should_SetTheGlobalMode_When_TheNewUserHasNoStore()
    {
        // Arrange
        SetupGlobalNewUserMode(Modes.Required);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Added, new ApplicationUser { Id = UserId }));

        // Assert
        VerifyModeSet(Modes.Required);
        _storeService.Verify(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
    }

    [Fact]
    public async Task Handle_Should_SetTheGlobalMode_When_TheStoreDoesNotExist()
    {
        // Arrange
        _storeService.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), null, false)).ReturnsAsync([]);
        SetupGlobalNewUserMode(Modes.Required);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Added, new ApplicationUser { Id = UserId, StoreId = "unknown-store" }));

        // Assert
        VerifyModeSet(Modes.Required);
    }

    [Fact]
    public async Task Handle_Should_DoNothing_When_TheUserIsNotNew()
    {
        // Arrange
        SetupStore(StoreModes.AdminManaged, Modes.Required);
        SetupGlobalNewUserMode(Modes.Required);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Modified, new ApplicationUser { Id = UserId, StoreId = StoreId }));

        // Assert
        VerifyModeSet(null);
    }

    [Theory]
    [InlineData("Requried", 1)]
    [InlineData("use global setting", 0)]
    [InlineData(Modes.Required, 0)]
    public async Task Handle_Should_LogAWarningOnlyForAnUnknownStoreValue_IgnoringCase(string storeNewUserMode, int expectedWarnings)
    {
        // Arrange
        SetupStore(StoreModes.AdminManaged, storeNewUserMode);
        SetupGlobalNewUserMode(Modes.Required);

        // Act
        await CreateHandler().Handle(CreateEvent(EntryState.Added, new ApplicationUser { Id = UserId, StoreId = StoreId }));

        // Assert
        VerifyModeSet(Modes.Required);
        VerifyLogged(LogLevel.Warning, Times.Exactly(expectedWarnings));
    }

    [Fact]
    public async Task Handle_Should_LogTheErrorAndContinueWithTheNextUser_When_SettingTheModeFails()
    {
        // Arrange
        SetupStore(StoreModes.AdminManaged, Modes.Required);
        SetupGlobalNewUserMode(Modes.Off);
        _modeService.Setup(x => x.SetUserModeAsync("user-1", It.IsAny<string>())).ThrowsAsync(new InvalidOperationException());
        var user1 = new ApplicationUser { Id = "user-1", StoreId = StoreId };
        var user2 = new ApplicationUser { Id = "user-2", StoreId = StoreId };
        var changedEvent = new UserChangedEvent(
        [
            new GenericChangedEntry<ApplicationUser>(user1, user1, EntryState.Added),
            new GenericChangedEntry<ApplicationUser>(user2, user2, EntryState.Added),
        ]);

        // Act
        await CreateHandler().Handle(changedEvent);

        // Assert
        _modeService.Verify(x => x.SetUserModeAsync("user-2", Modes.Required), Times.Once());
        VerifyLogged(LogLevel.Error, Times.Once());
    }

    private NewUserMfaModeEventHandler CreateHandler()
    {
        return new NewUserMfaModeEventHandler(_storeService.Object, _settingsManager.Object, _modeService.Object, _logger.Object);
    }

    private void SetupStore(string storeMode, string storeNewUserMode)
    {
        var store = new Store
        {
            Id = StoreId,
            Settings =
            [
                new ObjectSettingEntry(MfaModuleSettings.StoreMode) { Value = storeMode },
                new ObjectSettingEntry(MfaModuleSettings.StoreNewUserMode) { Value = storeNewUserMode },
            ],
        };

        _storeService.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), null, false)).ReturnsAsync([store]);
    }

    private void SetupGlobalNewUserMode(string mode)
    {
        _settingsManager
            .Setup(x => x.GetObjectSettingAsync(MfaModuleSettings.NewUserMode.Name, null, null))
            .ReturnsAsync(new ObjectSettingEntry(MfaModuleSettings.NewUserMode) { Value = mode });
    }

    private void VerifyModeSet(string expectedMode)
    {
        if (expectedMode is null)
        {
            _modeService.Verify(x => x.SetUserModeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }
        else
        {
            _modeService.Verify(x => x.SetUserModeAsync(UserId, expectedMode), Times.Once());
        }
    }

    private void VerifyLogged(LogLevel level, Times times)
    {
        _logger.Verify(x => x.Log(
            level,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(),
            It.IsAny<Func<It.IsAnyType, Exception, string>>()), times);
    }

    private static UserChangedEvent CreateEvent(EntryState state, ApplicationUser user)
    {
        return new UserChangedEvent([new GenericChangedEntry<ApplicationUser>(user, user, state)]);
    }
}
