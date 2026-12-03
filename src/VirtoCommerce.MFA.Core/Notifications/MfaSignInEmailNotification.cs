using VirtoCommerce.NotificationsModule.Core.Model;

namespace VirtoCommerce.MFA.Core.Notifications;

public class MfaSignInEmailNotification : EmailNotification
{
    public MfaSignInEmailNotification()
        : base(nameof(MfaSignInEmailNotification))
    {
    }

    public string Code { get; set; }

    /// <summary>
    /// The code lifetime in whole minutes; empty when it is shorter than a minute.
    /// </summary>
    public int? ExpiresInMinutes { get; set; }
}
