using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Versionist.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// The edition of one version (media source) of a movie.
/// </summary>
/// <param name="Id">Media source id (the id of that version's item).</param>
/// <param name="Path">File path.</param>
/// <param name="Name">Name Jellyfin gives to that version.</param>
/// <param name="Edition">Its edition, or null.</param>
public sealed record SourceEdition(string Id, string? Path, string? Name, ResolvedEdition? Edition);

/// <summary>
/// Resolves editions of library items, with the current configuration.
/// </summary>
public class EditionService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IServerConfigurationManager _serverConfiguration;
    private readonly object _lock = new();
    private EditionCatalog? _catalog;
    private PluginConfiguration? _catalogConfig;
    private EditionOverrideStore? _overrides;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditionService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="serverConfiguration">Server configuration.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public EditionService(ILibraryManager libraryManager, IServerConfigurationManager serverConfiguration, ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _serverConfiguration = serverConfiguration;
        LoggerFactory = loggerFactory;
    }

    private ILoggerFactory LoggerFactory { get; }

    /// <summary>
    /// Gets the plugin configuration.
    /// </summary>
    public static PluginConfiguration Configuration => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>
    /// Gets the edition types for the current configuration.
    /// </summary>
    public EditionCatalog Catalog
    {
        get
        {
            var config = Configuration;
            lock (_lock)
            {
                // Jellyfin replaces the configuration object when it is saved.
                if (_catalog is null || !ReferenceEquals(_catalogConfig, config))
                {
                    _catalog = new EditionCatalog(config);
                    _catalogConfig = config;
                }

                return _catalog;
            }
        }
    }

    /// <summary>
    /// Gets the administrator's choices.
    /// </summary>
    public EditionOverrideStore Overrides
    {
        get
        {
            lock (_lock)
            {
                if (_overrides is null)
                {
                    var dir = Plugin.Instance?.DataFolderPath ?? Path.Combine(Path.GetTempPath(), "versionist");
                    _overrides = new EditionOverrideStore(Path.Combine(dir, "overrides.json"), LoggerFactory.CreateLogger<EditionOverrideStore>());
                }

                return _overrides;
            }
        }
    }

    /// <summary>
    /// Gets the language used when a request does not say which one it wants.
    /// </summary>
    public string DefaultLanguage
    {
        get
        {
            var configured = Configuration.DefaultLanguage;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured;
            }

            var server = _serverConfiguration.Configuration;
            return !string.IsNullOrWhiteSpace(server.UICulture) ? server.UICulture
                : !string.IsNullOrWhiteSpace(server.PreferredMetadataLanguage) ? server.PreferredMetadataLanguage
                : "en";
        }
    }

    /// <summary>
    /// Gets a movie by id, or null if the id is not a movie.
    /// </summary>
    /// <param name="id">Item id.</param>
    /// <returns>The movie, or null.</returns>
    public Video? GetMovie(Guid id)
    {
        return _libraryManager.GetItemById(id) is Video video && video.GetBaseItemKind() == BaseItemKind.Movie ? video : null;
    }

    /// <summary>
    /// Resolves the edition of a media file.
    /// </summary>
    /// <param name="path">File path.</param>
    /// <returns>The edition, or null.</returns>
    public ResolvedEdition? ResolvePath(string? path)
    {
        return EditionResolver.Resolve(path, Catalog, Overrides);
    }

    /// <summary>
    /// Gets the editions of every version of a movie.
    /// </summary>
    /// <param name="movie">The movie.</param>
    /// <returns>One entry per version (a single one for a movie with one file).</returns>
    public IReadOnlyList<SourceEdition> GetSourceEditions(Video movie)
    {
        if (!HasVersions(movie))
        {
            return new[] { new SourceEdition(movie.Id.ToString("N"), movie.Path, movie.Name, ResolvePath(movie.Path)) };
        }

        return movie.GetMediaSources(false)
            .Select(s => new SourceEdition(s.Id, s.Path, s.Name, ResolvePath(s.Path)))
            .ToArray();
    }

    /// <summary>
    /// Gets the edition shown under a movie's title: the edition of its file, or, for a movie
    /// grouping several versions, their common edition (null when they differ).
    /// </summary>
    /// <param name="movie">The movie.</param>
    /// <returns>The edition, or null.</returns>
    public ResolvedEdition? GetDisplayEdition(Video movie)
    {
        var sources = GetSourceEditions(movie);
        var first = sources[0].Edition;
        return first is not null && sources.All(s => first.SameAs(s.Edition)) ? first : null;
    }

    /// <summary>
    /// Gets a value indicating whether a movie groups several versions.
    /// </summary>
    /// <param name="movie">The movie.</param>
    /// <returns>True when it has alternate versions.</returns>
    public static bool HasVersions(Video movie)
    {
        return movie.LocalAlternateVersions.Length > 0 || movie.LinkedAlternateVersions.Length > 0;
    }
}
