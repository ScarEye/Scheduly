namespace Scheduly.Identity.Api;

public static class RefreshCookies
{
    public const string Name = "scheduly_refresh";

    public static void Write(HttpContext http, string refreshToken)
    {
        http.Response.Cookies.Append(Name, refreshToken, Options(http, TimeSpan.FromDays(14)));
    }

    public static void Clear(HttpContext http)
    {
        http.Response.Cookies.Delete(Name, Options(http, TimeSpan.Zero));
    }

    public static string? Read(HttpContext http) =>
        http.Request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static CookieOptions Options(HttpContext http, TimeSpan lifetime) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = "/api/identity",
        MaxAge = lifetime,
        IsEssential = true,
    };
}
