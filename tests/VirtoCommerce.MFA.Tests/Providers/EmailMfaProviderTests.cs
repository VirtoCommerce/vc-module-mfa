using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.MFA.Core.Models;
using VirtoCommerce.MFA.Core.Notifications;
using VirtoCommerce.MFA.Data.Providers;
using VirtoCommerce.NotificationsModule.Core.Model;
using VirtoCommerce.NotificationsModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.StoreModule.Core.Model;
using Xunit;

namespace VirtoCommerce.MFA.Tests.Providers;

[Trait("Category", "Unit")]
public class EmailMfaProviderTests
{
    private const string DefaultSender = "noreply@acme.com";
    private const string NotificationSender = "mfa@acme.com";
    private const string StoreId = "test-store";

    private readonly Mock<INotificationSender> _notificationSender = new();

    [Theory]
    [InlineData("john.smith@acme.com", "j•••h@acme.com")]
    [InlineData("jo@acme.com", "j•••@acme.com")]
    [InlineData("j@acme.com", "•••@acme.com")]
    [InlineData("not-an-email", "not-an-email")]
    [InlineData(null, null)]
    public void GetDestination_Should_MaskTheLocalPart(string email, string expected)
    {
        // Arrange
        var provider = CreateProvider(notificationFrom: null);

        // Act
        var destination = provider.GetDestination(new ApplicationUser { Email = email });

        // Assert
        Assert.Equal(expected, destination);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task SendCodeAsync_Should_SendFromTheDefaultSender_When_NeitherTheStoreNorTheNotificationNamesOne(string notificationFrom)
    {
        // Arrange
        var provider = CreateProvider(notificationFrom);
        var store = new Store { Id = StoreId };

        // Act
        await provider.SendCodeAsync(store, new ApplicationUser { Email = "john.smith@acme.com" }, "246810");

        // Assert
        VerifySentFrom(DefaultSender);
    }

    [Fact]
    public async Task SendCodeAsync_Should_SendFromTheNotificationSender_When_TheSignInHasNoStore()
    {
        // Arrange
        var provider = CreateProvider(NotificationSender);

        // Act
        await provider.SendCodeAsync(store: null, new ApplicationUser { Email = "john.smith@acme.com" }, "246810");

        // Assert
        VerifySentFrom(NotificationSender);
    }

    private EmailMfaProvider CreateProvider(string notificationFrom)
    {
        var notificationSearchService = new Mock<INotificationSearchService>();
        notificationSearchService
            .Setup(x => x.SearchNotificationsAsync(It.IsAny<NotificationSearchCriteria>()))
            .ReturnsAsync((NotificationSearchCriteria criteria) => new NotificationSearchResult
            {
                Results =
                [
                    new MfaSignInEmailNotification
                    {
                        IsActive = true,
                        From = notificationFrom,
                        TenantIdentity = new TenantIdentity(criteria.TenantId, criteria.TenantType),
                    },
                ],
            });

        return new EmailMfaProvider(Mock.Of<IMemberService>(), notificationSearchService.Object, _notificationSender.Object,
            NullLogger<EmailMfaProvider>.Instance, Options.Create(new MfaOptions()),
            Options.Create(new EmailSendingOptions { DefaultSender = DefaultSender }));
    }

    private void VerifySentFrom(string expectedSender)
    {
        _notificationSender.Verify(x => x.ScheduleSendNotificationAsync(It.Is<Notification>(n =>
            ((MfaSignInEmailNotification)n).From == expectedSender)), Times.Once);
    }
}
