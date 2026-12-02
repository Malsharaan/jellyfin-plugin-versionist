using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Versionist.Editions;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Versionist.Api;

/// <summary>
/// Adds the edition to the items sent by the API, for the apps that cannot show the coloured label:
/// <list type="bullet">
/// <item>appends it to movie titles ("Movie · Extended Cut") for apps not listed as rich clients;</item>
/// <item>names each version of a grouped movie after its edition, for every app.</item>
/// </list>
/// Only the response is changed: nothing is written to the library.
/// </summary>
public partial class TitleSuffixFilter : IAsyncResultFilter
{
    private readonly EditionService _editions;
    private readonly IAuthorizationContext _authorizationContext;
    private readonly ILogger<TitleSuffixFilter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TitleSuffixFilter"/> class.
    /// </summary>
    /// <param name="editions">Edition service.</param>
    /// <param name="authorizationContext">Authorization context.</param>
    /// <param name="logger">Logger.</param>
    public TitleSuffixFilter(EditionService editions, IAuthorizationContext authorizationContext, ILogger<TitleSuffixFilter> logger)
    {
        _editions = editions;
        _authorizationContext = authorizationContext;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        try
        {
            if (context.Result is ObjectResult { Value: not null } result)
            {
                await ProcessAsync(context.HttpContext, result.Value).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Never break Jellyfin's API because of a label.
            _logger.LogWarning(ex, "Versionist: cannot add editions to {Path}", context.HttpContext.Request.Path);
        }

        await next().ConfigureAwait(false);
    }

    /// <summary>
    /// Gets a value indicating whether a client shows the coloured labels itself.
    /// </summary>
    /// <param name="client">Client name.</param>
    /// <param name="richClients">Configured rich clients.</param>
    /// <returns>True for rich clients.</returns>
    internal static bool IsRichClient(string? client, IEnumerable<string> richClients)
    {
        return !string.IsNullOrWhiteSpace(client)
               && richClients.Any(c => !string.IsNullOrWhiteSpace(c) && client.Trim().Equals(c.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets the app name declared in a Jellyfin authorization header
    /// (<c>MediaBrowser Client="Jellyfin Web", Device=...</c>).
    /// </summary>
    /// <param name="header">Header value.</param>
    /// <returns>The client name, or null.</returns>
    internal static string? ParseClient(string? header)
    {
        if (string.IsNullOrEmpty(header))
        {
            return null;
        }

        var match = ClientRegex().Match(header);
        return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value).Trim() : null;
    }

    private static string? GetDeclaredClient(HttpRequest request)
    {
        foreach (var name in new[] { HeaderNames.Authorization, "X-Emby-Authorization" })
        {
            var client = ParseClient(request.Headers[name].ToString());
            if (!string.IsNullOrEmpty(client))
            {
                return client;
            }
        }

        return null;
    }

    [GeneratedRegex(@"(?:^|[\s,])Client\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClientRegex();

    /// <summary>
    /// Gets the preferred language of an Accept-Language header ("fr-FR,fr;q=0.9" → "fr-FR").
    /// </summary>
    /// <param name="header">Header value.</param>
    /// <returns>Language, or null.</returns>
    internal static string? FirstLanguage(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        var first = header.Split(',')[0].Split(';')[0].Trim();
        return first.Length == 0 || first == "*" ? null : first;
    }

    /// <summary>
    /// Builds the suffixed title.
    /// </summary>
    /// <param name="name">Title.</param>
    /// <param name="separator">Separator.</param>
    /// <param name="label">Edition label.</param>
    /// <returns>The new title (unchanged if it already ends with the label).</returns>
    internal static string AppendSuffix(string name, string separator, string label)
    {
        return name.EndsWith(label, StringComparison.OrdinalIgnoreCase) ? name : name + separator + label;
    }

    private async Task ProcessAsync(HttpContext http, object value)
    {
        var dtos = value switch
        {
            BaseItemDto dto => new[] { dto },
            QueryResult<BaseItemDto> query => query.Items,
            IEnumerable<BaseItemDto> list => list,
            _ => null
        };

        IEnumerable<MediaSourceInfo>? playbackSources = value is PlaybackInfoResponse playback ? playback.MediaSources : null;
        if (dtos is null && playbackSources is null)
        {
            return;
        }

        var config = EditionService.Configuration;
        var language = FirstLanguage(http.Request.Headers[HeaderNames.AcceptLanguage].ToString()) ?? _editions.DefaultLanguage;

        if (playbackSources is not null)
        {
            if (config.RenameMediaSources)
            {
                RenameSources(playbackSources.ToList(), language);
            }

            return;
        }

        var movies = dtos!.Where(d => d is not null && d.Type == BaseItemKind.Movie).ToList();
        if (movies.Count == 0)
        {
            return;
        }

        var suffix = false;
        if (config.EnableTitleSuffix)
        {
            // The app's own declaration first: with an API key, Jellyfin reports the key's name instead.
            var client = GetDeclaredClient(http.Request);
            if (client is null)
            {
                var auth = await _authorizationContext.GetAuthorizationInfo(http.Request).ConfigureAwait(false);
                client = auth?.Client;
            }

            suffix = !IsRichClient(client, config.RichClients ?? Array.Empty<string>());
        }

        var catalog = _editions.Catalog;
        foreach (var dto in movies)
        {
            if (config.RenameMediaSources && dto.MediaSources is { Length: > 1 })
            {
                RenameSources(dto.MediaSources, language);
            }

            if (!suffix || string.IsNullOrEmpty(dto.Name))
            {
                continue;
            }

            var movie = _editions.GetMovie(dto.Id);
            var edition = movie is null ? null : _editions.GetDisplayEdition(movie);
            if (edition is not null)
            {
                dto.Name = AppendSuffix(dto.Name, config.SuffixSeparator ?? " · ", edition.GetLabel(catalog, language));
            }
        }
    }

    private void RenameSources(IReadOnlyList<MediaSourceInfo> sources, string language)
    {
        if (sources.Count < 2)
        {
            return;
        }

        var catalog = _editions.Catalog;
        var labels = sources.Select(s => _editions.ResolvePath(s.Path)?.GetLabel(catalog, language)).ToArray();

        // Rename only when every version has its own, distinct label: otherwise Jellyfin's names
        // (which include the quality) are the only way to tell them apart.
        if (labels.Any(l => l is null) || labels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != labels.Length)
        {
            return;
        }

        for (var i = 0; i < sources.Count; i++)
        {
            sources[i].Name = labels[i];
        }
    }
}
