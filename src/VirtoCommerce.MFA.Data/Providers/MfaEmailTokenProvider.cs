using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VirtoCommerce.MFA.Core;
using VirtoCommerce.MFA.Core.Models;
using VirtoCommerce.MFA.Data.Services;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MFA.Data.Providers;

public class MfaEmailTokenProvider(IOptions<MfaOptions> options, TimeProvider timeProvider) : EmailTokenProvider<ApplicationUser>
{
    [Obsolete("Use the constructor with the MFA options and the time provider, otherwise the configured code lifetime is ignored.")]
    public MfaEmailTokenProvider()
        : this(Options.Create(new MfaOptions()), TimeProvider.System)
    {
    }

    public override async Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var email = await manager.GetEmailAsync(user);

        return !string.IsNullOrWhiteSpace(email);
    }

    public override async Task<bool> ValidateAsync(string purpose, string token, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        if (purpose == ModuleConstants.Security.IdentityTwoFactorPurpose &&
            MfaCodeStamp.IsExpired(await GetCodeStampAsync(manager, user), timeProvider.GetUtcNow(), options.Value.CodeLifetime))
        {
            return false;
        }

        return await base.ValidateAsync(purpose, token, manager, user);
    }

    public override async Task<string> GetUserModifierAsync(string purpose, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var modifier = await base.GetUserModifierAsync(purpose, manager, user);

        if (purpose != ModuleConstants.Security.IdentityTwoFactorPurpose)
        {
            return modifier;
        }

        var codeStamp = await GetCodeStampAsync(manager, user);

        return $"{modifier}:{codeStamp}";
    }

    private static Task<string> GetCodeStampAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        return manager.GetAuthenticationTokenAsync(user, ModuleConstants.Security.CodeStampLoginProvider, ModuleConstants.Security.CodeStampName);
    }
}
