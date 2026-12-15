using System.Threading.Tasks;

namespace VirtoCommerce.MFA.Core.Services;

public interface IMfaCodeAttemptLimiter
{
    Task<bool> HasAttemptsLeftAsync(string userId);

    Task<bool> TryConsumeAttemptAsync(string userId);

    Task ResetAsync(string userId);

    /// <summary>
    /// How many seconds until the user may enter a code again; empty while attempts are left.
    /// </summary>
    Task<int?> GetRetryAfterSecondsAsync(string userId) => Task.FromResult<int?>(null);
}
