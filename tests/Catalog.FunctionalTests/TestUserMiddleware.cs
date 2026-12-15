using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace eShop.Catalog.FunctionalTests;

/// <summary>Signs a request in with the role named in its header. Requests without it stay anonymous.</summary>
class TestUserMiddleware(RequestDelegate next)
{
    public const string RoleHeader = "x-test-role";

    public Task Invoke(HttpContext httpContext)
    {
        if (httpContext.Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", "test-user"), new Claim(ClaimTypes.Role, role.ToString())], "test"));
        }

        return next(httpContext);
    }
}
