using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.Versionist.Configuration;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// The effective edition types and languages: the built-in ones merged with the administrator's
/// configuration. Immutable snapshot, rebuilt when the configuration changes.
/// </summary>
public sealed class EditionCatalog
{
    private readonly Dictionary<string, EditionType> _byKey;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditionCatalog"/> class.
    /// </summary>
    /// <param name="configuration">Plugin configuration (null = defaults only).</param>
    public EditionCatalog(PluginConfiguration? configuration)
    {
        var defaults = DefaultEditions.Create();
        var configured = configuration?.EditionTypes ?? Array.Empty<EditionType>();

        var types = new List<EditionType>();
        foreach (var type in configured.Where(t => !string.IsNullOrWhiteSpace(t.Key)))
        {
            if (types.Any(t => string.Equals(t.Key, type.Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            types.Add(type);
        }

        // Built-in types missing from the configuration (first run, or added by a newer version).
        foreach (var type in defaults)
        {
            if (!types.Any(t => string.Equals(t.Key, type.Key, StringComparison.OrdinalIgnoreCase)))
            {
                types.Add(type);
            }
        }

        Types = types;
        _byKey = types.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        _defaultsByKey = defaults.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);

        var languages = new List<string>(DefaultEditions.Languages);
        foreach (var lang in (configuration?.ExtraLanguages ?? Array.Empty<string>())
                     .Concat(types.SelectMany(t => t.Labels ?? Array.Empty<EditionLabel>()).Select(l => l.Language)))
        {
            var code = NormalizeLanguage(lang);
            if (code.Length > 0 && !languages.Contains(code, StringComparer.OrdinalIgnoreCase))
            {
                languages.Add(code);
            }
        }

        Languages = languages;
        CustomColor = string.IsNullOrWhiteSpace(configuration?.CustomColor) ? DefaultEditions.CustomColor : configuration!.CustomColor;
    }

    private readonly Dictionary<string, EditionType> _defaultsByKey;

    /// <summary>
    /// Gets all types, in detection priority order.
    /// </summary>
    public IReadOnlyList<EditionType> Types { get; }

    /// <summary>
    /// Gets the known language codes.
    /// </summary>
    public IReadOnlyList<string> Languages { get; }

    /// <summary>
    /// Gets the colour of free-text editions.
    /// </summary>
    public string CustomColor { get; }

    /// <summary>
    /// Gets a type by key.
    /// </summary>
    /// <param name="key">Type key.</param>
    /// <returns>The type, or null.</returns>
    public EditionType? Get(string? key)
    {
        return key is not null && _byKey.TryGetValue(key, out var type) ? type : null;
    }

    /// <summary>
    /// Gets the label of a type in a language, falling back to the base language
    /// ("pt-BR" → "pt"), to the built-in translation, then to English and finally to the key.
    /// </summary>
    /// <param name="type">Edition type.</param>
    /// <param name="language">Requested language (any casing, "fr", "fr-FR", "fr_FR"...).</param>
    /// <returns>The label.</returns>
    public string GetLabel(EditionType type, string? language)
    {
        var candidates = LanguageCandidates(language);
        _defaultsByKey.TryGetValue(type.Key, out var builtIn);

        foreach (var lang in candidates)
        {
            var text = FindLabel(type, lang) ?? (builtIn is null ? null : FindLabel(builtIn, lang));
            if (text is not null)
            {
                return text;
            }
        }

        return type.Key;
    }

    /// <summary>
    /// Normalizes a language code: lower-case, '-' separator ("pt_BR" → "pt-br").
    /// </summary>
    /// <param name="language">Language code.</param>
    /// <returns>Normalized code, or an empty string.</returns>
    public static string NormalizeLanguage(string? language)
    {
        return (language ?? string.Empty).Trim().Replace('_', '-').ToLowerInvariant();
    }

    private static List<string> LanguageCandidates(string? language)
    {
        var result = new List<string>();
        var code = NormalizeLanguage(language);
        if (code.Length > 0)
        {
            result.Add(code);
            var dash = code.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0)
            {
                result.Add(code[..dash]);
            }
        }

        result.Add("en");
        return result;
    }

    private static string? FindLabel(EditionType type, string language)
    {
        var label = (type.Labels ?? Array.Empty<EditionLabel>())
            .FirstOrDefault(l => NormalizeLanguage(l.Language) == language && !string.IsNullOrWhiteSpace(l.Text));
        return label?.Text.Trim();
    }

    /// <summary>
    /// Gets a type's colour, or the custom colour when the type has none.
    /// </summary>
    /// <param name="type">Edition type (null for free text).</param>
    /// <returns>A CSS colour.</returns>
    public string GetColor(EditionType? type)
    {
        return type is null || string.IsNullOrWhiteSpace(type.Color) ? CustomColor : type.Color.Trim();
    }

    /// <summary>
    /// Returns a string representation of the catalog for diagnostics.
    /// </summary>
    /// <returns>Type keys.</returns>
    public override string ToString()
    {
        return string.Join(", ", Types.Select(t => t.Key.ToString(CultureInfo.InvariantCulture)));
    }
}
