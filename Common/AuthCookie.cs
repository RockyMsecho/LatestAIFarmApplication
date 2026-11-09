namespace FarmManagement.API.Common;

/// <summary>
/// The sign-in token lives in an HttpOnly cookie, so scripts running in the page (for example
/// injected by a cross-site-scripting bug) cannot read it. SameSite=Strict plus the required
/// X-AIFarm-Request header protect state-changing calls from cross-site forgery.
/// </summary>
public static class AuthCookie
{
    public const string Name = "aifarm_auth";
    public const string RequestHeader = "X-AIFarm-Request";

    public static CookieOptions Options(HttpRequest request, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        Expires = expires
    };
}
