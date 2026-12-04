using System;

namespace VirtoCommerce.MFA.Core.Models;

public class MfaOptions
{
    /// <summary>
    /// The Identity Email provider accepts a code for at least this long; a longer code lifetime would promise more than it keeps.
    /// </summary>
    public static readonly TimeSpan MaxCodeLifetime = TimeSpan.FromMinutes(6);

    public TimeSpan TwoFactorTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a sent code is accepted, from the moment it was sent. The sign-in email tells it to the user.
    /// At most <see cref="MaxCodeLifetime"/>. Keep it longer than <see cref="CodeResendInterval"/>,
    /// so a new code can be requested as soon as the previous one expires.
    /// </summary>
    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan CodeResendInterval { get; set; } = TimeSpan.FromSeconds(30);

    public int MaxCodeAttempts { get; set; } = 3;

    public bool DisableEnforcement { get; set; }
}
