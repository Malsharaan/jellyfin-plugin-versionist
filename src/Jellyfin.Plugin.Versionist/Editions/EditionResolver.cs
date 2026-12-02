using System;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// The edition of one media file, ready to display.
/// </summary>
/// <param name="Key">Type key, or <see cref="DefaultEditions.CustomKey"/>.</param>
/// <param name="Text">Free text (custom editions only).</param>
/// <param name="Color">CSS colour.</param>
/// <param name="IsManual">True when set by the administrator.</param>
public sealed record ResolvedEdition(string Key, string? Text, string Color, bool IsManual)
{
    /// <summary>
    /// Gets the label in a language.
    /// </summary>
    /// <param name="catalog">Edition catalog.</param>
    /// <param name="language">Language code.</param>
    /// <returns>The label.</returns>
    public string GetLabel(EditionCatalog catalog, string? language)
    {
        if (Text is not null)
        {
            return Text;
        }

        var type = catalog.Get(Key);
        return type is null ? Key : catalog.GetLabel(type, language);
    }

    /// <summary>
    /// Gets a value indicating whether two files show the same edition.
    /// </summary>
    /// <param name="other">Other edition.</param>
    /// <returns>True when equal for display.</returns>
    public bool SameAs(ResolvedEdition? other)
    {
        return other is not null
            && string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Text, other.Text, StringComparison.Ordinal);
    }
}

/// <summary>
/// Resolves the edition of a file: administrator override first, then automatic detection.
/// </summary>
public static class EditionResolver
{
    /// <summary>
    /// Resolves the edition of a media file.
    /// </summary>
    /// <param name="path">Media file path.</param>
    /// <param name="catalog">Edition types.</param>
    /// <param name="overrides">Administrator choices (optional).</param>
    /// <returns>The edition, or null when the file has none.</returns>
    public static ResolvedEdition? Resolve(string? path, EditionCatalog catalog, EditionOverrideStore? overrides)
    {
        var manual = overrides?.Get(path);
        if (manual is not null)
        {
            if (string.Equals(manual.Key, DefaultEditions.NoneKey, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(manual.Key, DefaultEditions.CustomKey, StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(manual.Text)
                    ? null
                    : new ResolvedEdition(DefaultEditions.CustomKey, manual.Text.Trim(), Pick(manual.Color, catalog.CustomColor), true);
            }

            var type = catalog.Get(manual.Key);
            if (type is not null)
            {
                return new ResolvedEdition(type.Key, null, Pick(manual.Color, catalog.GetColor(type)), true);
            }

            // The type was deleted from the configuration: fall back to detection.
        }

        var detected = EditionDetector.Detect(path, catalog);
        if (detected is null)
        {
            return null;
        }

        return detected.Text is not null
            ? new ResolvedEdition(DefaultEditions.CustomKey, detected.Text, catalog.CustomColor, false)
            : new ResolvedEdition(detected.Key, null, catalog.GetColor(catalog.Get(detected.Key)), false);
    }

    private static string Pick(string? color, string fallback)
    {
        return string.IsNullOrWhiteSpace(color) ? fallback : color.Trim();
    }
}
