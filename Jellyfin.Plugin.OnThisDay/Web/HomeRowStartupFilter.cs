using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OnThisDay.Web;

/// <summary>
/// Puts <see cref="HomeRowScriptMiddleware"/> in front of the web server.
/// </summary>
public class HomeRowStartupFilter : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.UseMiddleware<HomeRowScriptMiddleware>();
            next(app);
        };
    }
}

/// <summary>
/// Adds one script tag to the web client's index.html as it is sent to the browser.
/// The file on disk is never changed, so removing the plugin leaves nothing behind
/// and a Jellyfin update can't undo it.
/// </summary>
public class HomeRowScriptMiddleware
{
    private const string Marker = "data-plugin=\"OnThisDay\"";
    private const string ScriptTag = "<script " + Marker + " defer src=\"../OnThisDay/ClientScript\"></script>";
    private const int LargestPage = 4 * 1024 * 1024;

    private readonly RequestDelegate _next;
    private readonly ILogger<HomeRowScriptMiddleware> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="HomeRowScriptMiddleware"/> class.
    /// </summary>
    /// <param name="next">The rest of the web server.</param>
    /// <param name="logger">Logger.</param>
    public HomeRowScriptMiddleware(RequestDelegate next, ILogger<HomeRowScriptMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// Handles one request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsWebClientPage(context))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Ask for the whole page, plain, so the tag can be added to it.
        var headers = context.Request.Headers;
        headers.Remove("Accept-Encoding");
        headers.Remove("If-None-Match");
        headers.Remove("If-Modified-Since");
        headers.Remove("If-Range");
        headers.Remove("Range");

        var browser = context.Response.Body;
        using var page = new MemoryStream();
        context.Response.Body = page;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = browser;
        }

        page.Position = 0;
        byte[]? changed = null;
        try
        {
            changed = AddScriptTag(context, page);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "On This Day: could not add the home row to the page; sending it unchanged");
        }

        if (changed is null)
        {
            page.Position = 0;
            await page.CopyToAsync(browser, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        // The page now differs from the file, so the browser must not keep it by the file's tag.
        context.Response.Headers.Remove("ETag");
        context.Response.Headers.Remove("Last-Modified");
        context.Response.Headers.Remove("Accept-Ranges");
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = changed.Length;
        await browser.WriteAsync(changed, context.RequestAborted).ConfigureAwait(false);
    }

    private static bool IsWebClientPage(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method))
        {
            return false;
        }

        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null || !configuration.EnableHomeRow)
        {
            return false;
        }

        var path = context.Request.Path.Value;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        return path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase);
    }

    private static byte[]? AddScriptTag(HttpContext context, MemoryStream page)
    {
        if (context.Response.StatusCode != StatusCodes.Status200OK
            || page.Length == 0
            || page.Length > LargestPage)
        {
            return null;
        }

        var contentType = context.Response.ContentType;
        if (contentType is null || !contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var html = Encoding.UTF8.GetString(page.GetBuffer(), 0, (int)page.Length);
        if (html.Contains(Marker, StringComparison.Ordinal))
        {
            return null;
        }

        var bodyEnd = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (bodyEnd < 0)
        {
            return null;
        }

        return Encoding.UTF8.GetBytes(html.Insert(bodyEnd, ScriptTag));
    }
}
