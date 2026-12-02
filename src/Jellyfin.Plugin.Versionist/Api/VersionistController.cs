using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Versionist.Editions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Versionist.Api;

/// <summary>
/// Edition label sent to apps.
/// </summary>
/// <param name="Key">Type key ("custom" for free text).</param>
/// <param name="Label">Label in the requested language.</param>
/// <param name="Color">CSS colour.</param>
/// <param name="IsManual">True when set by the administrator.</param>
public sealed record EditionDto(string Key, string Label, string Color, bool IsManual);

/// <summary>
/// The editions of one version of a movie.
/// </summary>
/// <param name="Id">Media source id.</param>
/// <param name="Name">Jellyfin's name for this version.</param>
/// <param name="FileName">File name.</param>
/// <param name="Edition">Edition, or null.</param>
/// <param name="ManualKey">Administrator's choice (null = automatic).</param>
/// <param name="ManualText">Administrator's free text.</param>
/// <param name="ManualColor">Administrator's colour.</param>
public sealed record SourceEditionDto(string Id, string? Name, string? FileName, EditionDto? Edition, string? ManualKey, string? ManualText, string? ManualColor);

/// <summary>
/// The editions of a movie.
/// </summary>
/// <param name="Id">Item id.</param>
/// <param name="Edition">Edition shown under the title (null when none or when the versions differ).</param>
/// <param name="Sources">One entry per version.</param>
public sealed record ItemEditionsDto(string Id, EditionDto? Edition, IReadOnlyList<SourceEditionDto> Sources);

/// <summary>
/// An edition type, as offered in the administrator's dialog.
/// </summary>
/// <param name="Key">Type key.</param>
/// <param name="Label">Label in the requested language.</param>
/// <param name="Color">CSS colour.</param>
public sealed record EditionTypeDto(string Key, string Label, string Color);

/// <summary>
/// The list of edition types.
/// </summary>
/// <param name="Types">Enabled types.</param>
/// <param name="CustomColor">Colour of free-text editions.</param>
public sealed record EditionListDto(IReadOnlyList<EditionTypeDto> Types, string CustomColor);

/// <summary>
/// Everything the configuration page needs.
/// </summary>
/// <param name="Types">All types, built-in translations included.</param>
/// <param name="Languages">Known languages.</param>
/// <param name="BuiltInKeys">Keys of the built-in types (cannot be deleted).</param>
/// <param name="BuiltInLanguages">Built-in languages (cannot be removed).</param>
/// <param name="Defaults">Built-in types with their default values.</param>
public sealed record CatalogDto(IReadOnlyList<EditionType> Types, IReadOnlyList<string> Languages, IReadOnlyCollection<string> BuiltInKeys, IReadOnlyList<string> BuiltInLanguages, IReadOnlyList<EditionType> Defaults);

/// <summary>
/// Administrator's choice for one version.
/// </summary>
public class SetEditionRequest
{
    /// <summary>
    /// Gets or sets the type key, "custom" for free text or "none" for no edition.
    /// </summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the free text.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets an optional colour (#rrggbb).
    /// </summary>
    public string? Color { get; set; }
}

/// <summary>
/// Versionist API.
/// </summary>
[ApiController]
[Route("Versionist")]
public partial class VersionistController : ControllerBase
{
    private readonly EditionService _editions;

    /// <summary>
    /// Initializes a new instance of the <see cref="VersionistController"/> class.
    /// </summary>
    /// <param name="editions">Edition service.</param>
    public VersionistController(EditionService editions)
    {
        _editions = editions;
    }

    /// <summary>
    /// Gets the web app script (public: it contains no data).
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("client.js")]
    [AllowAnonymous]
    public ActionResult GetScript() => Resource("Web.versionist.js", "application/javascript");

    /// <summary>
    /// Gets the web app stylesheet.
    /// </summary>
    /// <returns>The stylesheet.</returns>
    [HttpGet("client.css")]
    [AllowAnonymous]
    public ActionResult GetStyle() => Resource("Web.versionist.css", "text/css");

    /// <summary>
    /// Gets the editions shown under the titles of several movies.
    /// </summary>
    /// <param name="ids">Comma-separated item ids.</param>
    /// <param name="lang">Language.</param>
    /// <returns>Edition by item id (only movies that have one).</returns>
    [HttpGet("Items")]
    [Authorize]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<Dictionary<string, EditionDto>> GetItems([FromQuery, Required] string ids, [FromQuery] string? lang)
    {
        var result = new Dictionary<string, EditionDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(500))
        {
            if (!Guid.TryParse(raw, out var id))
            {
                continue;
            }

            var movie = _editions.GetMovie(id);
            var edition = movie is null ? null : _editions.GetDisplayEdition(movie);
            if (edition is not null)
            {
                result[raw] = ToDto(edition, lang);
            }
        }

        return result;
    }

    /// <summary>
    /// Gets the editions of a movie and of each of its versions.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <param name="lang">Language.</param>
    /// <returns>The editions.</returns>
    [HttpGet("Items/{itemId}")]
    [Authorize]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<ItemEditionsDto> GetItem([FromRoute] Guid itemId, [FromQuery] string? lang)
    {
        var movie = _editions.GetMovie(itemId);
        if (movie is null)
        {
            return NotFound();
        }

        var sources = _editions.GetSourceEditions(movie).Select(s =>
        {
            var manual = _editions.Overrides.Get(s.Path);
            return new SourceEditionDto(
                s.Id,
                s.Name,
                Path.GetFileName(s.Path),
                s.Edition is null ? null : ToDto(s.Edition, lang),
                manual?.Key,
                manual?.Text,
                manual?.Color);
        }).ToArray();

        var display = _editions.GetDisplayEdition(movie);
        return new ItemEditionsDto(itemId.ToString("N"), display is null ? null : ToDto(display, lang), sources);
    }

    /// <summary>
    /// Sets the edition of one version of a movie (administrators only).
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <param name="sourceId">Media source id.</param>
    /// <param name="request">The choice.</param>
    /// <returns>No content.</returns>
    [HttpPost("Items/{itemId}/Sources/{sourceId}")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult SetSource([FromRoute] Guid itemId, [FromRoute] string sourceId, [FromBody] SetEditionRequest request)
    {
        var path = FindSourcePath(itemId, sourceId);
        if (path is null)
        {
            return NotFound();
        }

        var key = (request.Key ?? string.Empty).Trim();
        var known = string.Equals(key, DefaultEditions.NoneKey, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(key, DefaultEditions.CustomKey, StringComparison.OrdinalIgnoreCase)
                    || _editions.Catalog.Get(key) is not null;
        if (!known)
        {
            return BadRequest("Unknown edition type.");
        }

        var text = request.Text?.Trim();
        if (string.Equals(key, DefaultEditions.CustomKey, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(text))
        {
            return BadRequest("A custom edition needs a text.");
        }

        if (text is { Length: > 60 })
        {
            return BadRequest("The text is limited to 60 characters.");
        }

        var color = string.IsNullOrWhiteSpace(request.Color) ? null : request.Color.Trim();
        if (color is not null && !ColorRegex().IsMatch(color))
        {
            return BadRequest("The colour must be #rrggbb.");
        }

        _editions.Overrides.Set(path, new EditionOverride
        {
            Key = key.ToLowerInvariant(),
            Text = string.Equals(key, DefaultEditions.CustomKey, StringComparison.OrdinalIgnoreCase) ? text : null,
            Color = color
        });
        return NoContent();
    }

    /// <summary>
    /// Returns one version of a movie to automatic detection (administrators only).
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <param name="sourceId">Media source id.</param>
    /// <returns>No content.</returns>
    [HttpDelete("Items/{itemId}/Sources/{sourceId}")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult ResetSource([FromRoute] Guid itemId, [FromRoute] string sourceId)
    {
        var path = FindSourcePath(itemId, sourceId);
        if (path is null)
        {
            return NotFound();
        }

        _editions.Overrides.Set(path, null);
        return NoContent();
    }

    /// <summary>
    /// Gets the enabled edition types, for the administrator's dialog.
    /// </summary>
    /// <param name="lang">Language.</param>
    /// <returns>The types.</returns>
    [HttpGet("Editions")]
    [Authorize]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<EditionListDto> GetEditions([FromQuery] string? lang)
    {
        var catalog = _editions.Catalog;
        var language = lang ?? _editions.DefaultLanguage;
        var types = catalog.Types
            .Where(t => t.Enabled)
            .Select(t => new EditionTypeDto(t.Key, catalog.GetLabel(t, language), catalog.GetColor(t)))
            .ToArray();
        return new EditionListDto(types, catalog.CustomColor);
    }

    /// <summary>
    /// Gets the complete catalog for the configuration page (administrators only).
    /// </summary>
    /// <returns>The catalog.</returns>
    [HttpGet("Catalog")]
    [Authorize(Policy = "RequiresElevation")]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<CatalogDto> GetCatalog()
    {
        var catalog = _editions.Catalog;
        var defaults = DefaultEditions.Create();

        // Complete each type with the built-in translations it does not override, so the page shows them.
        var types = catalog.Types.Select(t =>
        {
            var builtIn = defaults.FirstOrDefault(d => string.Equals(d.Key, t.Key, StringComparison.OrdinalIgnoreCase));
            var labels = (t.Labels ?? Array.Empty<EditionLabel>()).Where(l => !string.IsNullOrWhiteSpace(l.Text)).ToList();
            foreach (var label in builtIn?.Labels ?? Array.Empty<EditionLabel>())
            {
                if (!labels.Any(l => EditionCatalog.NormalizeLanguage(l.Language) == label.Language))
                {
                    labels.Add(label);
                }
            }

            return new EditionType { Key = t.Key, Color = t.Color, Enabled = t.Enabled, Keywords = t.Keywords, Labels = labels.ToArray() };
        }).ToArray();

        return new CatalogDto(types, catalog.Languages, DefaultEditions.Keys, DefaultEditions.Languages, defaults);
    }

    private string? FindSourcePath(Guid itemId, string sourceId)
    {
        var movie = _editions.GetMovie(itemId);
        if (movie is null)
        {
            return null;
        }

        return _editions.GetSourceEditions(movie)
            .FirstOrDefault(s => string.Equals(s.Id, sourceId, StringComparison.OrdinalIgnoreCase)
                                 || (Guid.TryParse(s.Id, out var a) && Guid.TryParse(sourceId, out var b) && a == b))?.Path;
    }

    private EditionDto ToDto(ResolvedEdition edition, string? lang)
    {
        return new EditionDto(edition.Key, edition.GetLabel(_editions.Catalog, lang ?? _editions.DefaultLanguage), edition.Color, edition.IsManual);
    }

    private ActionResult Resource(string name, string contentType)
    {
        var assembly = typeof(VersionistController).Assembly;
        var stream = assembly.GetManifestResourceStream($"{typeof(Plugin).Namespace}.{name}");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=86400";
        return File(stream, contentType + "; charset=utf-8");
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorRegex();
}
