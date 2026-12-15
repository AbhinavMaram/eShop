namespace eShop.Ordering.FunctionalTests;

class AutoAuthorizeMiddleware
{
    public const string IDENTITY_ID = "9e3163b9-1ae6-4652-9dc6-7898ab7b7a00";

    // Lets a test act as another customer, or in a role such as Admin.
    public const string UserHeader = "x-test-user";
    public const string RoleHeader = "x-test-role";

    private readonly RequestDelegate _next;

    public AutoAuthorizeMiddleware(RequestDelegate rd)
    {
        _next = rd;
    }

    public async Task Invoke(HttpContext httpContext)
    {
        var identity = new ClaimsIdentity("cookies");
        var userId = httpContext.Request.Headers.TryGetValue(UserHeader, out var user) ? user.ToString() : IDENTITY_ID;

        identity.AddClaim(new Claim("sub", userId));
        identity.AddClaim(new Claim("unique_name", userId));
        identity.AddClaim(new Claim(ClaimTypes.Name, userId));
        if (httpContext.Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));
        }

        httpContext.User = new ClaimsPrincipal(identity);

        await _next.Invoke(httpContext);
    }
}
