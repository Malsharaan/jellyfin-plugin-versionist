using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// An edition found for a file: a known type, or a free text.
/// </summary>
/// <param name="Key">Type key, or <see cref="DefaultEditions.CustomKey"/> for free text.</param>
/// <param name="Text">Free text (custom editions only).</param>
public sealed record DetectedEdition(string Key, string? Text);

/// <summary>
/// Detects the edition of a movie from its file name.
/// </summary>
public static partial class EditionDetector
{
    /// <summary>
    /// Detects the edition of a file.
    /// <list type="number">
    /// <item>A Plex / Radarr tag <c>{edition-Extended Cut}</c> in the file or folder name wins.</item>
    /// <item>Otherwise the keywords of each type are searched in the part of the file name after
    /// the year, so that titles such as "Uncut Gems (2019)" or "The Final Cut (2004)" are not taken
    /// for editions. The earliest keyword wins; on a tie, the first type in priority order.</item>
    /// </list>
    /// </summary>
    /// <param name="path">File path.</param>
    /// <param name="catalog">Edition types.</param>
    /// <returns>The edition, or null.</returns>
    public static DetectedEdition? Detect(string? path, EditionCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(path);
        var folder = Path.GetFileName(Path.GetDirectoryName(path) ?? string.Empty);

        foreach (var name in new[] { stem, folder })
        {
            var tag = EditionTagRegex().Match(name ?? string.Empty);
            if (tag.Success)
            {
                var text = tag.Groups[1].Value.Trim();
                var type = MatchKeywords(Normalize(text), catalog);
                return type is not null ? new DetectedEdition(type, null) : new DetectedEdition(DefaultEditions.CustomKey, text);
            }
        }

        var key = MatchKeywords(Normalize(AfterYear(stem)), catalog);
        return key is null ? null : new DetectedEdition(key, null);
    }

    /// <summary>
    /// Normalizes text for keyword matching: lower case, no accents, no apostrophes,
    /// any other punctuation turned into single spaces, padded with one space on each side.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <returns>Normalized text.</returns>
    public static string Normalize(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length + 2);
        sb.Append(' ');
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '`')
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (sb[^1] != ' ')
            {
                sb.Append(' ');
            }
        }

        if (sb[^1] != ' ')
        {
            sb.Append(' ');
        }

        return sb.ToString();
    }

    private static string? MatchKeywords(string normalized, EditionCatalog catalog)
    {
        string? best = null;
        var bestPos = int.MaxValue;
        var bestLength = 0;

        foreach (var type in catalog.Types.Where(t => t.Enabled))
        {
            foreach (var keyword in type.Keywords ?? Array.Empty<string>())
            {
                var k = Normalize(keyword);
                if (k.Trim().Length == 0)
                {
                    continue;
                }

                var pos = normalized.IndexOf(k, StringComparison.Ordinal);
                if (pos < 0)
                {
                    continue;
                }

                if (pos < bestPos || (pos == bestPos && k.Length > bestLength))
                {
                    best = type.Key;
                    bestPos = pos;
                    bestLength = k.Length;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Returns the part of a file name after its year ("Title (2001) - Extended Cut" → " - Extended Cut").
    /// Without a year the whole name is returned.
    /// </summary>
    /// <param name="stem">File name without extension.</param>
    /// <returns>The text to search.</returns>
    internal static string AfterYear(string stem)
    {
        // "(2019)" is the Jellyfin naming convention; prefer it so that "1917 (2019)" uses 2019.
        var match = ParenthesizedYearRegex().Match(stem);
        if (!match.Success)
        {
            match = YearRegex().Match(stem);
        }

        return match.Success ? stem[(match.Index + match.Length)..] : stem;
    }

    [GeneratedRegex(@"[\(\[](?:19|20)\d{2}[\)\]]", RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesizedYearRegex();

    [GeneratedRegex(@"\{edition-([^}]+)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EditionTagRegex();

    // A 4-digit year 1900-2099 between separators, e.g. "(2001)", ".2001.", " 2001 ", "[2001]".
    [GeneratedRegex(@"(?<=^|[\s.\(\[_-])(?:19|20)\d{2}(?=$|[\s.\)\]_-])", RegexOptions.CultureInvariant)]
    private static partial Regex YearRegex();
}
