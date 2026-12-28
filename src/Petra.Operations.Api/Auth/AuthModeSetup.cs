using Microsoft.AspNetCore.Authentication;

namespace Petra.Operations.Api.Auth;

/// <summary>
/// Selects the authentication scheme from the <c>Auth:Mode</c> setting. There is
/// deliberately no default: header identities must never be switched on, or
/// authentication left out, by accident.
/// </summary>
public static class AuthModeSetup
{
    public const string DevHeaderMode = "DevHeader";

    /// <summary>Registers the configured scheme and returns the mode.</summary>
    public static string AddPetraAuthentication(this IServiceCollection services, IConfiguration config)
    {
        var mode = config["Auth:Mode"];
        switch (mode)
        {
            case DevHeaderMode:
                services.AddAuthentication(DevAuthConstants.Scheme)
                    .AddScheme<AuthenticationSchemeOptions, DevAuthenticationHandler>(DevAuthConstants.Scheme, null);
                return mode;
            default:
                throw new InvalidOperationException(
                    $"Auth:Mode is {(string.IsNullOrEmpty(mode) ? "not set" : $"'{mode}', which is not recognised")}. " +
                    $"Valid values: {DevHeaderMode}.");
        }
    }

    public static void WarnIfIdentitiesAreUnverified(this ILogger logger, string mode)
    {
        if (mode == DevHeaderMode)
        {
            logger.LogWarning(
                "Auth:Mode is {Mode}: callers' identities are NOT verified. Anyone who can reach this API " +
                "can act as any user or role by setting the {UserHeader} and {RoleHeader} headers.",
                mode, DevAuthConstants.UserHeader, DevAuthConstants.RoleHeader);
        }
    }
}
