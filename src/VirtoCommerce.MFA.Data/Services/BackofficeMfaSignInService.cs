using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using VirtoCommerce.MFA.Core;
using VirtoCommerce.MFA.Core.Models;
using VirtoCommerce.MFA.Core.Services;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Events;
using VirtoCommerce.Platform.Core.Security.SignInLog;
using VirtoCommerce.Platform.Security.Exceptions;

namespace VirtoCommerce.MFA.Data.Services;

public class BackofficeMfaSignInService(
    SignInManager<ApplicationUser> signInManager,
    IMfaService mfaService,
    IMfaCodeAttemptLimiter codeAttemptLimiter,
    IEventPublisher eventPublisher,
    MfaErrorDescriber errorDescriber)
    : IBackofficeMfaSignInService
{
    private UserManager<ApplicationUser> UserManager => signInManager.UserManager;

    public virtual async Task<MfaResult> SendCodeAsync(string provider = null)
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return MfaResult.Fail(MfaOutcome.InvalidTwoFactorToken);
        }

        if (await IsBackofficeAccessDeniedAsync(user))
        {
            return await FailAsync(MfaResult.Fail(MfaOutcome.SignInNotAllowed, user, provider));
        }

        var result = await mfaService.SendCodeAsync(user, provider);
        if (result.Outcome is MfaOutcome.Success or MfaOutcome.ResendTooSoon)
        {
            return result;
        }

        return await FailAsync(result);
    }

    public virtual async Task<MfaResult> SignInAsync(string code, string provider = null, bool rememberMe = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(code);

        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return MfaResult.Fail(MfaOutcome.InvalidTwoFactorToken);
        }

        if (await IsBackofficeAccessDeniedAsync(user))
        {
            return await FailAsync(MfaResult.Fail(MfaOutcome.SignInNotAllowed, user, provider));
        }

        var validation = await mfaService.ValidateUserAsync(user);
        if (validation.Outcome != MfaOutcome.Success)
        {
            return await FailAsync(validation);
        }

        var mfaProvider = await mfaService.GetProviderAsync(user, provider);
        if (mfaProvider == null)
        {
            return await FailAsync(MfaResult.Fail(MfaOutcome.ProviderNotAvailable, user, provider));
        }

        var refusal = await CheckCodeAttemptAsync(user, mfaProvider);
        if (refusal != null)
        {
            return await FailAsync(refusal);
        }

        var signInResult = await signInManager.TwoFactorSignInAsync(mfaProvider.Name, code, rememberMe, rememberClient: false);
        if (signInResult.IsLockedOut)
        {
            return await FailAsync(MfaResult.Fail(MfaOutcome.AccountLocked, await UserManager.FindByIdAsync(user.Id), mfaProvider.Name));
        }

        if (signInResult.IsNotAllowed)
        {
            return await FailAsync(MfaResult.Fail(MfaOutcome.SignInNotAllowed, user, mfaProvider.Name));
        }

        if (!signInResult.Succeeded)
        {
            return await FailAsync(await GetWrongCodeResultAsync(user, mfaProvider));
        }

        user = await UserManager.FindByIdAsync(user.Id);

        if (!await mfaService.AcceptCodeAsync(user, mfaProvider))
        {
            await signInManager.SignOutAsync();
            return await FailAsync(MfaResult.Fail(MfaOutcome.AcceptedCodeNotRecorded, user, mfaProvider.Name));
        }

        await codeAttemptLimiter.ResetAsync(user.Id);

        try
        {
            user.LastLoginDate = DateTime.UtcNow;
            await UserManager.UpdateAsync(user);
        }
        catch (DuplicateEmailException)
        {
            await signInManager.SignOutAsync();
            return await FailAsync(MfaResult.Fail(MfaOutcome.DuplicateEmail, user, mfaProvider.Name));
        }

        // Two-factor sign-in only follows a password sign-in: every other sign-in bypasses it
        await signInManager.SignInAsync(user, rememberMe, SignInType.Password);

        await eventPublisher.Publish(new UserLoginEvent(user));

        var result = MfaResult.Succeed(user, mfaProvider.Name);
        await PublishSignInAttemptAsync(result);

        return result;
    }

    protected virtual Task<bool> IsBackofficeAccessDeniedAsync(ApplicationUser user)
    {
        return UserManager.IsInRoleAsync(user, PlatformConstants.Security.SystemRoles.Customer);
    }

    /// <summary>
    /// Refuses the code before it is checked: an expired code, or a wrong code limit already reached.
    /// Otherwise counts the attempt and returns null.
    /// </summary>
    protected virtual async Task<MfaResult> CheckCodeAttemptAsync(ApplicationUser user, IMfaProvider mfaProvider)
    {
        // An expired code can't be accepted, so it is not checked and costs the user no attempt
        if (await mfaService.IsCodeExpiredAsync(user, mfaProvider))
        {
            return MfaResult.Fail(MfaOutcome.CodeExpired, user, mfaProvider.Name);
        }

        if (!await codeAttemptLimiter.TryConsumeAttemptAsync(user.Id))
        {
            return await GetCodeAttemptsExceededResultAsync(user, mfaProvider);
        }

        return null;
    }

    /// <summary>
    /// A wrong code that spent the last attempt reports the limit and the wait at once, not after one more code.
    /// </summary>
    protected virtual async Task<MfaResult> GetWrongCodeResultAsync(ApplicationUser user, IMfaProvider mfaProvider)
    {
        var retryAfterSeconds = await codeAttemptLimiter.GetRetryAfterSecondsAsync(user.Id);
        if (retryAfterSeconds == null)
        {
            return MfaResult.Fail(MfaOutcome.InvalidCode, user, mfaProvider.Name);
        }

        var result = MfaResult.Fail(MfaOutcome.CodeAttemptsExceeded, user, mfaProvider.Name);
        result.RetryAfterSeconds = retryAfterSeconds;

        return result;
    }

    protected virtual async Task<MfaResult> GetCodeAttemptsExceededResultAsync(ApplicationUser user, IMfaProvider mfaProvider)
    {
        var result = MfaResult.Fail(MfaOutcome.CodeAttemptsExceeded, user, mfaProvider.Name);
        result.RetryAfterSeconds = await codeAttemptLimiter.GetRetryAfterSecondsAsync(user.Id);

        return result;
    }

    protected virtual async Task<MfaResult> FailAsync(MfaResult result)
    {
        await PublishSignInAttemptAsync(result);

        return result;
    }

    protected virtual Task PublishSignInAttemptAsync(MfaResult result)
    {
        var isSucceeded = result.Outcome == MfaOutcome.Success;
        var attempt = AbstractTypeFactory<UserSignInAttemptEvent>.TryCreateInstance();

        attempt.UserName = result.User.UserName;
        attempt.UserId = result.User.Id;
        attempt.Succeeded = isSucceeded;
        attempt.FailureReason = isSucceeded ? null : errorDescriber.GetFailureReason(result.Outcome);
        attempt.SignInType = ModuleConstants.Security.SignInType;
        attempt.Provider = result.Provider;
        attempt.StoreId = result.User.StoreId;
        attempt.MemberId = result.User.MemberId;

        return eventPublisher.Publish(attempt);
    }
}
