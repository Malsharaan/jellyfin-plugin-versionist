using System;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// A kind of edition (theatrical cut, director's cut...): its colour, the keywords that detect it
/// in file names and its label in each language. Arrays (not lists) are used on purpose: Jellyfin's
/// XML serializer appends to pre-filled lists instead of replacing them.
/// </summary>
public class EditionType
{
    /// <summary>
    /// Gets or sets the stable identifier (e.g. "extended"). Custom types use any other key.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CSS colour of the label (#rrggbb).
    /// </summary>
    public string Color { get; set; } = "#eeeeee";

    /// <summary>
    /// Gets or sets a value indicating whether this type is detected and displayed.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the keywords searched in file names (case, accents and punctuation are ignored).
    /// </summary>
    public string[] Keywords { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the label of this type in each language.
    /// </summary>
    public EditionLabel[] Labels { get; set; } = Array.Empty<EditionLabel>();
}

/// <summary>
/// The label of an edition type in one language.
/// </summary>
public class EditionLabel
{
    /// <summary>
    /// Gets or sets the language code (ISO 639-1, optionally with a region: "fr", "pt-BR").
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the displayed text.
    /// </summary>
    public string Text { get; set; } = string.Empty;
}
