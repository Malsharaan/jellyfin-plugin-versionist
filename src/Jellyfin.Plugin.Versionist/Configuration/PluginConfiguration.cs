using System;
using Jellyfin.Plugin.Versionist.Editions;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Versionist.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the edition types as edited by the administrator. Built-in types missing
    /// from this list are added with their defaults; empty means "all defaults".
    /// </summary>
    public EditionType[] EditionTypes { get; set; } = Array.Empty<EditionType>();

    /// <summary>
    /// Gets or sets languages added by the administrator (on top of the built-in ones).
    /// </summary>
    public string[] ExtraLanguages { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the colour of free-text editions.
    /// </summary>
    public string CustomColor { get; set; } = DefaultEditions.CustomColor;

    /// <summary>
    /// Gets or sets a value indicating whether the edition is appended to movie titles
    /// sent to apps that cannot show the coloured label (Android TV, Swiftfin, Kodi...).
    /// </summary>
    public bool EnableTitleSuffix { get; set; } = true;

    /// <summary>
    /// Gets or sets the text placed between the title and the edition in that suffix.
    /// </summary>
    public string SuffixSeparator { get; set; } = " · ";

    /// <summary>
    /// Gets or sets a value indicating whether the versions of a grouped movie are renamed
    /// with their edition in the version selector of every app.
    /// </summary>
    public bool RenameMediaSources { get; set; } = true;

    /// <summary>
    /// Gets or sets the app names (as sent in the "Client" authorization field) that show the
    /// coloured label themselves and must not receive the title suffix. Jellyfin Android and
    /// Jellyfin iOS show the server's web app, so they run the label script too.
    /// </summary>
    public string[] RichClients { get; set; } = { "Jellyfin Web", "Jellyfin Media Player", "Jellyfin Desktop", "Jellyfin Android", "Jellyfin iOS" };

    /// <summary>
    /// Gets or sets the language used for apps that do not send one (empty = server display language).
    /// </summary>
    public string DefaultLanguage { get; set; } = string.Empty;
}
