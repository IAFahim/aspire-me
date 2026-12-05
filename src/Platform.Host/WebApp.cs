namespace Platform.Host;

/// <summary>Serves the built web app (src/Platform.Web, built into wwwroot) and the headers every response carries.</summary>
internal static class WebApp
{
    // React sets a few style attributes (the module lamp colours), hence 'unsafe-inline' for styles only. No inline
    // scripts, no third-party origins: fonts are self-hosted.
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; " +
        "font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    public static WebApplication UseSecurityHeaders(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            var headers = http.Response.Headers;
            headers["Content-Security-Policy"] = ContentSecurityPolicy;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            await next(http);
        });
        return app;
    }

    /// <summary>Static files from wwwroot, and index.html for every other path so the web app's own routes work.</summary>
    public static WebApplication MapWebApp(this WebApplication app)
    {
        app.UseStaticFiles();
        var index = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
        app.MapFallback(async http =>
        {
            if (!index.Exists)
            {
                http.Response.StatusCode = StatusCodes.Status404NotFound;
                await http.Response.WriteAsync("The web app is not built into this host. Run `npm run build` at the repo root, or open the Vite dev server (Aspire resource \"web\").\n");
                return;
            }

            http.Response.ContentType = "text/html; charset=utf-8";
            http.Response.Headers.CacheControl = "no-cache";
            await http.Response.SendFileAsync(index);
        });
        return app;
    }
}
