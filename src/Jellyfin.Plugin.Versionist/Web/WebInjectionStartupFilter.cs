using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Versionist.Web;

/// <summary>
/// Adds a middleware, in front of Jellyfin's pipeline, that injects the Versionist script and
/// stylesheet into the web app's index.html when it is served. Nothing is written to the
/// jellyfin-web folder, so the injection survives server updates and disappears with the plugin.
/// </summary>
public class WebInjectionStartupFilter : IStartupFilter
{
    private const string Marker = "<!-- versionist -->";

    private readonly ILogger<WebInjectionStartupFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebInjectionStartupFilter"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public WebInjectionStartupFilter(ILogger<WebInjectionStartupFilter> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(InjectAsync);
            next(app);
        };
    }

    /// <summary>
    /// Returns the path prefix (base URL) of a request to the web app's index page,
    /// or null when the request is not for that page.
    /// </summary>
    /// <param name="path">Request path, including Jellyfin's base URL.</param>
    /// <returns>The base URL ("" or "/jellyfin"), or null.</returns>
    internal static string? GetIndexPrefix(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var suffix in new[] { "/web/index.html", "/web/" })
        {
            if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return path[..^suffix.Length];
            }
        }

        return null;
    }

    /// <summary>
    /// Inserts the tags before &lt;/head&gt; (or &lt;/body&gt;).
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="prefix">Base URL.</param>
    /// <param name="version">Cache-busting version.</param>
    /// <returns>The page with the tags, unchanged if already injected.</returns>
    internal static string Inject(string html, string prefix, string version)
    {
        if (html.Contains(Marker, StringComparison.Ordinal))
        {
            return html;
        }

        var tags = $"{Marker}<link rel=\"stylesheet\" href=\"{prefix}/Versionist/client.css?v={version}\">"
                   + $"<script defer src=\"{prefix}/Versionist/client.js?v={version}\"></script>";

        var at = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            at = html.IndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        }

        return at < 0 ? html + tags : html.Insert(at, tags);
    }

    // Hash of the script and stylesheet: browsers keep them for a day, so the URL must change
    // whenever their content does, even for a local build that keeps the same version number.
    private static readonly Lazy<string> ResourceVersion = new(() =>
    {
        var assembly = typeof(WebInjectionStartupFilter).Assembly;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var name in new[] { "Web.versionist.js", "Web.versionist.css" })
        {
            using var stream = assembly.GetManifestResourceStream($"{typeof(Plugin).Namespace}.{name}");
            if (stream is null)
            {
                continue;
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            hash.AppendData(memory.ToArray());
        }

        return Convert.ToHexString(hash.GetHashAndReset())[..12].ToLowerInvariant();
    });

    private async Task InjectAsync(HttpContext context, Func<Task> next)
    {
        var prefix = HttpMethods.IsGet(context.Request.Method) ? GetIndexPrefix(context.Request.Path.Value) : null;
        if (prefix is null)
        {
            await next().ConfigureAwait(false);
            return;
        }

        // Ask for the plain, complete page: no compression, no 304.
        context.Request.Headers.Remove(HeaderNames.AcceptEncoding);
        context.Request.Headers.Remove(HeaderNames.IfNoneMatch);
        context.Request.Headers.Remove(HeaderNames.IfModifiedSince);

        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next().ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        buffer.Position = 0;
        var contentType = context.Response.ContentType ?? string.Empty;
        if (context.Response.StatusCode != StatusCodes.Status200OK
            || !contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase)
            || context.Response.Headers.ContainsKey(HeaderNames.ContentEncoding))
        {
            await buffer.CopyToAsync(originalBody).ConfigureAwait(false);
            return;
        }

        string html;
        using (var reader = new StreamReader(buffer, Encoding.UTF8, true, 1024, leaveOpen: true))
        {
            html = await reader.ReadToEndAsync().ConfigureAwait(false);
        }

        var version = ResourceVersion.Value;
        var bytes = Encoding.UTF8.GetBytes(Inject(html, prefix, version));
        context.Response.Headers.Remove(HeaderNames.ETag);
        context.Response.Headers.Remove(HeaderNames.LastModified);
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = bytes.Length;
        await originalBody.WriteAsync(bytes).ConfigureAwait(false);
        _logger.LogDebug("Versionist: script injected into {Path}", context.Request.Path);
    }
}
