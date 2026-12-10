using System.Security.Claims;

namespace Petra.Operations.Api.Auth;

public sealed class DevAuthenticationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(DevAuthConstants.UserHeader, out var user)
            && context.Request.Headers.TryGetValue(DevAuthConstants.RoleHeader, out var role))
        {
            var roleValue = role.ToString();
            if (roleValue is DevAuthConstants.OperatorRole or DevAuthConstants.ApproverRole)
            {
                var claims = new[]
                {
                    new Claim(ClaimTypes.Name, user.ToString()),
                    new Claim(ClaimTypes.Role, roleValue),
                };
                var identity = new ClaimsIdentity(claims, authenticationType: DevAuthConstants.Scheme);
                context.User = new ClaimsPrincipal(identity);
            }
        }

        await next(context);
    }
}