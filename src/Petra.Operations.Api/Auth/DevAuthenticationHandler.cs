using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Petra.Operations.Api.Auth;

public sealed class DevAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string UserHeader = DevAuthConstants.UserHeader;
    public const string RoleHeader = DevAuthConstants.RoleHeader;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var user)
            || !Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var roleValue = role.ToString();
        if (roleValue is not (DevAuthConstants.OperatorRole or DevAuthConstants.ApproverRole))
        {
            return Task.FromResult(AuthenticateResult.Fail($"Unknown role '{roleValue}'."));
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, user.ToString()),
            new Claim(ClaimTypes.Role, roleValue),
        };
        var identity = new ClaimsIdentity(claims, authenticationType: DevAuthConstants.Scheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, DevAuthConstants.Scheme);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}