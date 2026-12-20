namespace DotArena.Server.Web;

/// <summary>
/// Browser security headers sent with every response: the game page, the operator page, the Blazor endpoints that
/// carry the plugin panel, static files and API answers alike, so no HTML response can go out without them.
/// </summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Everything the pages load comes from this origin. No page has an inline script, event handler attribute or
    /// <c>&lt;style&gt;</c> element; the one inline allowance is <c>style</c> attributes, which the trusted
    /// DotBoxDUi renderer sets on the plugin panel's layout nodes (host-chosen tokens such as <c>display:flex</c>,
    /// never plugin CSS). <c>connect-src 'self'</c> covers the game's and Blazor's same-origin WebSockets in
    /// CSP Level 3 browsers.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "style-src-attr 'unsafe-inline'; " +
        "img-src 'self'; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'none'; " +
        "frame-ancestors 'none'";

    /// <summary>Adds the headers to every response. Call it first, so responses ended by later middleware get them too.</summary>
    public static void Use(IApplicationBuilder app)
        => app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            return next(context);
        });
}
