using System;
using System.Globalization;

namespace VirtoCommerce.MFA.Data.Services;

/// <summary>
/// The code stamp is part of the email code, so a new stamp invalidates the previous code.
/// It also carries the time the code was issued at, which the code lifetime is measured from.
/// </summary>
public static class MfaCodeStamp
{
    private const char Separator = '.';

    private static readonly long _maxUnixTimeMilliseconds = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    public static string Create(DateTimeOffset issuedAt)
    {
        return $"{issuedAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)}{Separator}{Guid.NewGuid():N}";
    }

    /// <summary>
    /// A stamp written before the code lifetime existed carries no issue time and never expires here:
    /// the TOTP window of the token provider still limits its code.
    /// </summary>
    public static bool IsExpired(string codeStamp, DateTimeOffset now, TimeSpan lifetime)
    {
        var issuedAt = GetIssuedAt(codeStamp);

        return issuedAt != null && now >= issuedAt.Value + lifetime;
    }

    private static DateTimeOffset? GetIssuedAt(string codeStamp)
    {
        var separatorIndex = codeStamp?.IndexOf(Separator) ?? -1;
        if (separatorIndex < 1 ||
            !long.TryParse(codeStamp.AsSpan(0, separatorIndex), NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds) ||
            milliseconds > _maxUnixTimeMilliseconds)
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }
}
