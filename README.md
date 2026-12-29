# Multi-Factor Authentication Module

## Overview

The module adds multi-factor authentication (MFA) to password sign-ins: after the password, the user enters a one-time code sent by email. It covers the Backoffice and any other password sign-in without a store, and the storefront password sign-in of each store.

A store can require the code from everyone, from no one, or leave it to the users and organizations: an administrator sets their mode in the Backoffice, and in a store with `CustomerChoice` customers and organization maintainers turn it on and off themselves in the storefront.

The module is built on the ASP.NET Core Identity two-factor mechanism. It tells Identity which sign-ins require a second factor through the platform `ITwoFactorPolicy`, which the platform `SignInManager.IsTwoFactorEnabledAsync` consults for every password sign-in. The policy takes the `storeId` of the token request, if there is one, and the user's own store, and requires the second factor according to the platform and store settings. Identity then answers `RequiresTwoFactor` to password sign-ins and keeps the failed access count until the second factor is passed.

## Configuration

| Setting | Level and place in the Backoffice | Description | Default |
| --- | --- | --- | --- |
| `MultiFactorAuthentication.Enabled` | Global: Settings > Platform > Security | Requires the code for every Backoffice sign-in, and for every password sign-in to the token endpoint that names no store, an unknown store or a store that follows the global setting, or that is made by a user of such a store. | `false` |
| `MultiFactorAuthentication.StoreMode` | Store: Stores > store > Settings > Store > Security | Applies to the password sign-ins to the token endpoint that name this store, and to every password sign-in to the token endpoint of the users of this store. `Use global setting`: follow `MultiFactorAuthentication.Enabled`. `Enabled`: the code is required from everyone. `Disabled`: the code is not required from the store's own customers; Backoffice accounts and the users of other stores or without a store follow `MultiFactorAuthentication.Enabled` there. `AdminManaged`: required from the users and organizations an administrator set to `Required`. `CustomerChoice`: required from the users and organizations with the mode `Enabled` or `Required`; customers change their own mode, and organization maintainers the mode of their organization, in the storefront. | `Use global setting` |
| `MultiFactorAuthentication.NewUserMode` | Global: Settings > Platform > Security | The mode (`Off`, `Enabled` or `Required`) every new user gets, unless the user's store sets `MultiFactorAuthentication.StoreNewUserMode`; users created without a store, or with a store that doesn't exist, get it too. `Off` sets nothing. The mode matters only where a store reads it: `Enabled` in a `CustomerChoice` store, `Required` in an `AdminManaged` or `CustomerChoice` store. Existing users are not affected. Email verification does not have to be on: the sign-in code confirms the email, so a user who mistypes the email at registration can't sign in. | `Off` |
| `MultiFactorAuthentication.StoreNewUserMode` | Store: Stores > store > Settings > Store > Security | The mode every new user of this store gets, whatever `MultiFactorAuthentication.StoreMode` is. `Use global setting`: follow `MultiFactorAuthentication.NewUserMode`. `Off`, `Enabled`, `Required`: set that mode; `Off` sets nothing, even when the global setting is on. | `Use global setting` |

A new user gets the default mode when the platform creates the account (registration, invitation, the Backoffice, the API), not when the user first signs in, and an administrator can change it afterwards like any user mode. The values of `MultiFactorAuthentication.NewUserMode` and `MultiFactorAuthentication.StoreNewUserMode` are compared ignoring case; an unknown value is logged as a warning and treated as `Use global setting` in a store and as `Off` globally. `MultiFactorAuthentication.StoreMode` is read ignoring case too; an unknown store mode means `Use global setting`.

A password sign-in to the token endpoint requires the code when the store the request names requires it, or, when the request names no store, the global setting does. Tokens are not limited to the store the request names, so the user's own store (`ApplicationUser.StoreId`) applies too: a user whose own store requires the code, by its mode or by the user's or organization's mode, can't skip it by signing in without a store, or by naming another store that doesn't require it. For the same reason, a `Disabled` store lets in without the code only its own customers (`ApplicationUser.StoreId` is the store) that are not Backoffice accounts. Everyone else, such as an administrator without a store or a user of another store, follows the global setting there. A Backoffice account is an administrator (`IsAdministrator`), a user of the `Administrator` or `Manager` type, or a user the platform lets into the Backoffice through `IAdminUIAccessPolicy`: by default, any user with a permission, which can be limited in `VirtoCommerce:PlatformUI:Access`.

The Backoffice sign-in has no token request and follows only the global setting, for every user. Basic authentication follows the same rule.

| appsettings.json | Description | Default |
| --- | --- | --- |
| `MultiFactorAuthentication:TwoFactorTokenLifetime` | How long the second step stays open after the password: the two-factor token of the token endpoint and the two-factor cookie of the Backoffice. | `00:10:00` |
| `MultiFactorAuthentication:CodeLifetime` | How long a sent code is accepted, from the moment it was sent. The email with the code tells it to the user. At most 6 minutes: the Identity `Email` provider guarantees a code only for 6 minutes. Keep it longer than `CodeResendInterval`, so a new code can be requested as soon as the previous one expires. | `00:05:00` |
| `MultiFactorAuthentication:CodeResendInterval` | How often a code can be sent to a user by the same provider. Must be shorter than `TwoFactorTokenLifetime`. | `00:00:30` |
| `MultiFactorAuthentication:MaxCodeAttempts` | How many wrong codes a user can enter within `TwoFactorTokenLifetime`, at the token endpoint and on the Backoffice code screen together. | `3` |
| `MultiFactorAuthentication:DisableEnforcement` | Stops requiring the code whatever the settings say. A recovery switch for an administrator who can't pass the second factor; see below. | `false` |

Codes are sent by email to any user with an email, confirmed or not. When the user enters a code sent by email, the email is marked as confirmed: the code proves that the user owns the mailbox, like the confirmation link. This applies to the storefront and Backoffice sign-ins and to the code that confirms a change of the MFA mode in the storefront. Users who must confirm their email before they can sign in (_Required email verification_ in the store) stay locked until they do, so they never reach the code step.

**A user with lockout disabled cannot complete a sign-in that requires MFA.** The MFA mode blade of such a user shows a warning; `PUT /api/mfa/modes/users/{userId}` still saves any mode, so an API client checks `isLockoutEnabled` of the user status. The storefront doesn't let them change their own or their organization's mode. New accounts get lockout enabled unless `IdentityOptions:Lockout:AllowedForNewUsers` is `false`. The Backoffice can't change it, and `PUT /api/platform/security/users` keeps the saved value unless `Authorization:AllowUpdateProtectedUserFields` is `true`. So lockout is disabled by such an update (for example, by an integration that manages lockout itself), by the `updateUser` mutation of the profile API up to 3.1026.0 called with `platform:security:update`, which saved the user from the request as is, or directly in the database. **Before enabling MFA, enable lockout for the users it applies to**: turn `Authorization:AllowUpdateProtectedUserFields` on for the time of the update and save the accounts with `lockoutEnabled: true`, or set `LockoutEnabled` in `AspNetUsers` and restart the platform, which caches the users.

If an administrator can no longer sign in because of MFA, set `MultiFactorAuthentication:DisableEnforcement` to `true` in the configuration (for example, the `MultiFactorAuthentication__DisableEnforcement` environment variable), restart the platform, fix the account or the settings, and remove the switch. While the switch is on, the platform logs a warning at startup. The switch doesn't help a user whose own Identity two-factor setting is enabled (`TwoFactorEnabled`): the platform requires the code for them on its own. Since codes also go to an unconfirmed email, such a user with a mistyped email can't sign in until another administrator corrects the email or turns `TwoFactorEnabled` off, or the database is changed.

The storefront calls `POST /api/mfa/resend` on its own host. **When the storefront host forwards only some paths to the platform** (for example, an ingress with a list of routes), add `/api/mfa` next to `/api/otp`, `/connect/token` and `/graphql`; otherwise "Resend code" fails with `405`.

### User and organization modes

Every user and every organization has an MFA mode, kept in the platform object settings `MultiFactorAuthentication.UserMode` and `MultiFactorAuthentication.OrganizationMode`. Only the stores with `AdminManaged` or `CustomerChoice` read them; the other store modes, the global setting and the Backoffice sign-in ignore them.

| Mode | Set by | `AdminManaged` store | `CustomerChoice` store |
| --- | --- | --- | --- |
| `Off` (default) | Administrator, or the customer / organization maintainer in the storefront | Not required | Not required |
| `Enabled` | Administrator, or the customer / organization maintainer in the storefront | Not required | Required; the storefront can turn it off |
| `Required` | Administrator only | Required | Required; the storefront can't turn it off |

A user needs the code when their own mode or the mode of any of their contact's organizations requires it. The organization comes first: while the organization requires the code, the user's own mode changes nothing, and the storefront shows no switch for it.

In the Backoffice, the "Multi-factor authentication" widget of the user account and of the organization opens the mode blade. The blade lists every store with its MFA setting, whether the sign-in needs the code there and why; for a Backoffice user it also shows the Backoffice sign-in. The list follows the selected mode before it is saved.

The Admin Shell (the new Vue admin at `/apps/admin-shell/`) gets the same widget and blade from the module's plugin in `src/VirtoCommerce.MFA.Web/vue`: on the user blade of the Admin Shell and on the organization blade of the Customer module's Admin Shell plugin. The plugin uses the module's translations, so both admins show the same texts in every language. `vc-build Compress` builds it into `plugins/admin-shell/`; `SkipAdminShellPlugin=true` leaves it out.

### Permissions

| Permission | Allows |
| --- | --- |
| `mfa:read` | See the MFA mode and the status of users and organizations: the Backoffice widget and blade, and the `GET` endpoints below. |
| `mfa:manage` | Change the MFA mode of users and organizations, including `Required`. Give it together with `mfa:read`. |
| `xapi:my_organization:mfa:manage` | Storefront permission: change the MFA mode of the user's own organization in a `CustomerChoice` store. Add it to an organization role, for example "Organization maintainer". |

### Dependencies

The xAPI module (`VirtoCommerce.Xapi`) is an optional dependency. Without it the module protects every password sign-in as described here and the Backoffice manages the user and organization modes, but the storefront can't show or change them: the GraphQL schema below is registered only when xAPI is installed. The package includes `VirtoCommerce.Xapi.Core.dll` and the assemblies it depends on (listed in `module.keep`), so the module loads without xAPI.

The X-Frontend module (`VirtoCommerce.XFrontend`) is an optional dependency too: it lets the storefront find the plugin described in [Storefront widgets](#storefront-widgets).

## How it works

### Backoffice

1. The user signs in with the password on the Backoffice login page. When MFA is required, the platform sign-in answers `requiresTwoFactor` and Identity keeps the user in its two-factor cookie.
2. The login page goes to the code screen of the module, which sends the code with `POST /api/mfa/signin/send`.
3. The user enters the code, and `POST /api/mfa/signin/verify` (`code`, `rememberMe`, optional `provider`) completes the sign-in with `SignInManager.TwoFactorSignInAsync`. A wrong code counts toward the wrong code limit and the lockout. A correct code resets the failed attempt count and signs the user in.

### Token endpoint (storefront, apps)

1. The client signs in with the password grant: `POST /connect/token` (`grant_type=password`, `username`, `password`, optional `storeId`, optional `provider`). When MFA is required and the password is correct, the platform does not issue tokens. The module sends a code and the response is `400` with the `two_factor_required` error code:

    ```json
    {
      "error": "invalid_grant",
      "errors": [{ "code": "two_factor_required", "description": "..." }],
      "twoFactorToken": "CfDJ8...",
      "provider": "Email",
      "providers": [{ "name": "Email", "destination": "j•••h@acme.com" }],
      "resendSecondsRemaining": 30
    }
    ```

2. The client exchanges the code for tokens: `POST /connect/token` (`grant_type=mfa`, `two_factor_token`, `code`, and `storeId` when the first step named a store).
3. To send the code again, the client calls `POST /api/mfa/resend` (`twoFactorToken`, optional `provider`). The response has a new `twoFactorToken` to use from then on, which expires at the same time as the first one, and the `provider` the code was sent with. Within the time step of the Identity provider, the same code is sent again.

The two-factor token of a store sign-in can only be redeemed with the same `storeId`, and a token issued to confirm a mode change (see below) can't be redeemed for a sign-in.

`resendSecondsRemaining` tells the client how many seconds remain before it can request a new code. It comes with every response that sends a code and with the `resend_too_soon` error.

The two-factor token proves that the password was verified. It is an encrypted ticket with its id, the user, the store, the user's security stamp and the provider the current code was sent with, valid for `MultiFactorAuthentication:TwoFactorTokenLifetime` (10 minutes by default) from the password step. `provider` names the provider the code was sent with, and `providers` lists every provider available to the user with its masked destination. The tokens issued by the `mfa` grant, and the tokens refreshed from them, have the `amr` claim `mfa`. Codes are generated and verified by the Identity two-factor provider (`GenerateTwoFactorTokenAsync`, `VerifyTwoFactorTokenAsync`), which defines their length; the module limits their lifetime to `MultiFactorAuthentication:CodeLifetime`. The Backoffice code screen takes the six digits of the `Email` provider. The module adds no tables: the user and organization modes are platform object settings, and the wrong code limit, the redeemed two-factor tokens and the resend limit are kept in the platform Redis (see below).

### Storefront (xAPI)

With the xAPI module installed, the storefront reads and changes the modes over GraphQL. Every change is confirmed with a code sent to the current email of the account:

* `mfaSettings(storeId, organizationId)` returns the store mode, whether the current user's sign-in needs the code and what requires it (`requiredBy`: `None`, `Global`, `Store`, `Organization` or `User`), the user's and the organization's modes, whether the user may change them, whether the account has lockout enabled (`isLockoutEnabled`; without it neither mode can be changed), and the masked destination of the code.
* `requestMfaChangeCode(command: { storeId, organizationId })` sends a code and returns a two-factor token for the change: of the organization's mode when `organizationId` is given, otherwise of the user's mode. A request within `MultiFactorAuthentication:CodeResendInterval` sends nothing and returns a new two-factor token with `resendSecondsRemaining`: the code sent shortly before is still valid.
* `updateMfaUserMode(command: { storeId, enabled, twoFactorToken, code })` and `updateMfaOrganizationMode(command: { storeId, organizationId, enabled, twoFactorToken, code })` set the mode to `Enabled` or `Off` and return the new settings.

A change, and the code request before it, is refused with `mfa_self_service_not_allowed` outside a `CustomerChoice` store, `mfa_locked_by_administrator` when the changed mode is `Required`, `mfa_organization_not_allowed` when the user lacks `xapi:my_organization:mfa:manage` or the organization isn't theirs, and `lockout_disabled` when the account has lockout disabled. A refused code request sends no code. A refused code returns the same error codes as the sign-in.

The code doesn't protect the mode from whoever holds the session: they can change the email with `updatePersonalData` or `updateUser` and receive the next code at the new address. Against the profile API up to 3.1026.0, which keeps the confirmation on an email change, this was possible before. Against the current profile API, which resets the confirmation, it was closed in stores without email verification, where the new address can't be confirmed otherwise, and accepting codes at an unconfirmed email opens it again. Confirming the email change itself is covered by [VCST-6971](https://virtocommerce.atlassian.net/browse/VCST-6971).

### Storefront widgets

Customers change the modes in two storefront widgets: their own on Account > Security and the company's on Company > Info. The widgets are a storefront plugin in `src/VirtoCommerce.MFA.Web/StorefrontApp`: it ships in the module package and the storefront loads it at runtime. It needs a storefront with `@vc-frontend/core` 0.2.27 or a later 0.2 version, and `module_federation_enabled` on in its theme settings. Building the package needs Node 22 or 24 with corepack; `-p:SkipStorefrontPlugin=true` leaves the plugin out. See its [README](src/VirtoCommerce.MFA.Web/StorefrontApp/README.md).

### Backoffice and REST API

| Endpoint | Permission | Description |
| --- | --- | --- |
| `GET /api/mfa/modes/users/{userId}`, `GET /api/mfa/modes/organizations/{organizationId}` | `mfa:read` | The mode, for example `{ "mode": "Off" }`. |
| `PUT /api/mfa/modes/users/{userId}`, `PUT /api/mfa/modes/organizations/{organizationId}` | `mfa:manage` | Sets the mode, body `{ "mode": "Required" }`. An unknown mode returns `400`. |
| `GET /api/mfa/modes/users/{userId}/status`, `GET /api/mfa/modes/organizations/{organizationId}/status` | `mfa:read` | Whether the sign-in needs the code in every store and what requires it, the global setting and, for a Backoffice user, the Backoffice sign-in. For a user, each store is evaluated as that user's sign-in: `isRequiredByUserStore` marks the stores where the user's own store (`userStoreId`) requires the code, `isDisabledModeSkipped` the `Disabled` stores that don't let the user in without it, and `isLockoutEnabled` tells whether the account has lockout enabled. The optional `mode` query parameter evaluates that mode instead of the saved one. |

The code is sent by the `MfaSignInEmailNotification` notification in the user's default language, or the store's default language. A sign-in to a store uses the store's template and is sent from the store's email (`AdminEmail`, then `Email`); a sign-in without a store uses the global template and the default sender. If the notification is not active, no code is sent: the sign-in reports `mfa_provider_not_available` and a warning is logged. Like any notification, the email with the code is saved to the notification journal, so access to the journal should be limited to the people who may see sign-in codes.

## Rules

* MFA applies to password sign-ins only. External sign-in (Google, Microsoft Entra ID, etc.) uses the `bypassTwoFactor` option of Identity: the external provider is responsible for its own second factor. **If users sign in to the Backoffice with an external provider, enable MFA in that provider** (for example, Conditional Access in Microsoft Entra ID); `MultiFactorAuthentication.Enabled` does not protect those sign-ins. OTP sign-in, refresh tokens and API keys are not affected.
* Basic authentication is refused for users who require MFA; use an API key instead.
* A user whose own Identity two-factor setting is enabled (`TwoFactorEnabled` with an email) requires the code regardless of the MFA settings and of `MultiFactorAuthentication:DisableEnforcement`, as Identity defines.
* Accounts in the customer role (`__customer`) do not sign in to the Backoffice, with or without the code: the same rule as the Backoffice password sign-in.
* Wrong codes count toward the platform account lockout, shared with wrong passwords. While the code is pending, a correct password does not reset the failed attempt count; a correct code resets it. A locked account isn't sent a code.
* A user can enter at most `MultiFactorAuthentication:MaxCodeAttempts` wrong codes within `MultiFactorAuthentication:TwoFactorTokenLifetime` from the first one, whatever two-factor token or Backoffice session they come with, and on every platform instance when the platform uses Redis (see below). Each code is counted before it is checked, so parallel requests can't check more. A wrong code checked once no attempts are left already answers `code_attempts_exceeded` with the wait, and from then on no code is checked or sent and every MFA step answers `code_attempts_exceeded` until the period ends; a correct code clears the count. The account lockout stays the second limit. A two-factor token is also refused when a wrong code can't be counted toward the lockout.
* Only someone who knows the password can reach the code step, so a `code_attempts_exceeded` the user didn't cause means someone else knows the password. The user should change it; the sign-in log shows the `InvalidCode` and `CodeAttemptsExceeded` records of those attempts (the wrong code that spends the last attempt is recorded as `CodeAttemptsExceeded`).
* Every MFA step runs after the password is verified, so `lockout_disabled` and `mfa_provider_not_available` are always reported: they reveal nothing to someone without the password and tell the user what to fix. A lockout is reported at the token endpoint and by the resend endpoint only when `PasswordLogin:DetailedErrors` is enabled (otherwise `invalid_code` from the `mfa` grant and `login_failed` from the resend endpoint), and always on the Backoffice code screen, like the Backoffice login page. The sign-in log always records the real reason: the password step with `RequiresTwoFactor`, the code step with the `MFA` sign-in type, the provider and the user of the two-factor token. The Backoffice also logs why a code can't be sent. A refused two-factor token is logged with its user when the token can still be decrypted, for example an expired one.
* The email is both the second factor and the password recovery channel: whoever controls the mailbox can reset the password and receive the code. Email codes protect against a leaked password, not against a compromised mailbox; an authenticator app or a passkey is needed for that.
* A code is sent to a user by the same provider at most once per `MultiFactorAuthentication:CodeResendInterval`, whichever sign-in asks for it: the password grant, the resend endpoint or the Backoffice code screen. A request that comes too soon sends nothing and returns `resend_too_soon` with `resendSecondsRemaining`. The password grant still answers `two_factor_required` with a new two-factor token: the code sent shortly before is still valid. An accepted code ends the limit, so a sign-in right after it gets a new code at once.
* A code completes one sign-in, and only the last code sent is valid. The module replaces the Identity `Email` token provider with `MfaEmailTokenProvider`, which adds the user's code stamp to two-factor codes. The code stamp is kept in the Identity user tokens (`AspNetUserTokens`, login provider `VirtoCommerce.MFA`, name `CodeStamp`) and changes when a code is sent and when a code is accepted. So an accepted code is refused afterwards, also with a new two-factor token, in a new Backoffice session or on another platform instance; a new sign-in gets a new code at once; and a resend invalidates the code sent before. A refused code answers `invalid_code` and counts as a wrong code. `MfaEmailTokenProvider` also offers two-factor codes to an unconfirmed email, unlike the Identity provider. Other purposes of the `Email` provider are not affected.
* A code is accepted for `MultiFactorAuthentication:CodeLifetime` (5 minutes by default) from the moment it was sent; the code stamp carries the time it was sent. After that every MFA step answers `code_expired` without checking the code, so it is not counted as a wrong code. The email tells the lifetime in whole minutes: `MfaSignInEmailNotification.ExpiresInMinutes`, `{{ expires_in_minutes }}` in the template, empty when the lifetime is shorter than a minute. A code sent before the module limited the lifetime keeps the lifetime of the Identity provider.
* A two-factor token completes one sign-in: it is redeemed when the code is accepted, so two requests with the same token and code can't both sign in, also on different platform instances when the platform uses Redis, and it is refused once the user has signed in after it was issued (the user's last login date).
* Any change of the user's security stamp, for example a password change or a logout in another session, invalidates the two-factor token and the codes already sent.
* Apps that sign in to the token endpoint with a password without a store, such as vc-shell apps, must support the `two_factor_required` step when global MFA is enabled.

### Errors

| Code | Endpoint | Meaning |
| --- | --- | --- |
| `two_factor_required` | password grant | The password is correct, the code is required. |
| `missing_parameters` | `mfa` grant | Required parameters are missing. |
| `invalid_two_factor_token` | `mfa` grant, resend, Backoffice code screen | The sign-in session is invalid, expired, already used or belongs to another sign-in. Sign in with the password again. |
| `code_attempts_exceeded` | all | Too many wrong codes. Sign in again after `lockoutSecondsRemaining` seconds, at most `TwoFactorTokenLifetime`. |
| `code_expired` | `mfa` grant, storefront, Backoffice code screen | The code was sent more than `CodeLifetime` ago. Request a new one; the expired code is not counted as a wrong code. |
| `invalid_code` | `mfa` grant, Backoffice code screen | The code is wrong, expired, already used or replaced by a newer code. |
| `sign_in_not_allowed` | `mfa` grant, Backoffice code screen | The account can't sign in: to the Backoffice, or at all, for example when it is not active. |
| `lockout_disabled` | all | The account has lockout disabled, so it can't pass the second factor. Enable lockout for the account. |
| `mfa_provider_not_available` | all | No provider can deliver a code to the account, for example the account has no email or the notification is not active. Add the email or activate the notification. |
| `resend_too_soon` | resend, Backoffice code screen | A code has just been sent. Request a new one after `resendSecondsRemaining` seconds. The password grant and `requestMfaChangeCode` don't return it: they issue a new two-factor token for the code sent before. |
| `user_is_locked_out`, `user_is_temporary_locked_out` | all | The account is locked; `lockoutSecondsRemaining` is returned. |
| `login_failed` | password grant, resend, Backoffice code screen | Any other failure, for example a lockout at the token endpoint without `PasswordLogin:DetailedErrors`, or several accounts with the same email. |

## Extending

A new way to deliver the code, for example SMS, is added by registering an `IMfaProvider` implementation named after the ASP.NET Core Identity two-factor provider that generates and verifies its codes. Identity decides whether the provider is available to a user. A provider whose codes the user already has, such as an authenticator app, returns `false` from `SendsCode`: the module then sends nothing and applies no resend limit.

The wrong code limit (`IMfaCodeAttemptLimiter`), the redeemed two-factor tokens (`ITwoFactorTicketStore`) and the resend limit (`IMfaCodeDeliveryLimiter`) are kept in the platform Redis when `ConnectionStrings:RedisConnectionString` is set, so all platform instances share them. Each is a key with the time to live of its limit, so nothing is left to clean up. Without Redis they are kept in the memory of the platform instance, which is enough for one instance; a platform that runs on several instances needs Redis, as it does for its cache. When Redis can't be reached, every MFA step that reads or sets a limit fails rather than skip it, except clearing the wrong code count after an accepted code and ending the resend limit: these are logged as warnings, and what is left expires with its period.

Who requires MFA is decided by `IMfaRequirementService.GetRequirementAsync`; override it to change the rules. The overload with a `userMode` evaluates an unsaved user mode, and the protected `GetStoreRequirementAsync`, `CanSkipCodeInDisabledStoreAsync` and `IsBackofficeAccountAsync` decide the store, the `Disabled` store and the Backoffice account rules. The sign-in (`IsRequiredAsync`, `MfaTwoFactorPolicy`), the Backoffice status (`IMfaStatusService`) and the storefront (`IMfaSelfService`) all go through it, so they follow the changed rules. Overriding only `IsRequiredAsync` or `MfaTwoFactorPolicy` changes the sign-in but not what the Backoffice and the storefront show. The modes are read and saved by `IMfaModeService`. The errors and the sign-in log reasons of every outcome come from `MfaErrorDescriber`; register a derived class with `AddSingleton<MfaErrorDescriber, ...>()` to change them.

## References

* [Deployment](https://docs.virtocommerce.org/platform/developer-guide/Tutorials-and-How-tos/Tutorials/deploy-module-from-source-code/)
* [Installation](https://docs.virtocommerce.org/platform/user-guide/modules-installation/)
* [Home](https://virtocommerce.com)
* [Community](https://www.virtocommerce.org)

## License

Copyright (c) Virto Solutions LTD.  All rights reserved.

Licensed under the Virto Commerce Open Software License (the "License"); you
may not use this file except in compliance with the License. You may
obtain a copy of the License at

<https://virtocommerce.com/open-source-license>

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
implied.
