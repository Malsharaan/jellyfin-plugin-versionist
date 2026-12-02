using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// The built-in edition types, their default colours (all readable on Jellyfin's dark background)
/// and their labels in the built-in languages.
/// </summary>
public static class DefaultEditions
{
    /// <summary>
    /// Key used for free-text editions (admin text, or a {edition-...} tag matching no known type).
    /// </summary>
    public const string CustomKey = "custom";

    /// <summary>
    /// Key of an admin override meaning "this file has no edition".
    /// </summary>
    public const string NoneKey = "none";

    /// <summary>
    /// The languages shipped with the plugin.
    /// </summary>
    public static readonly string[] Languages = { "en", "fr", "de", "es", "it", "pt", "nl" };

    /// <summary>
    /// Colour of free-text editions.
    /// </summary>
    public const string CustomColor = "#e0e0e0";

    /// <summary>
    /// Gets fresh copies of the built-in types, in detection priority order.
    /// </summary>
    /// <returns>The built-in types.</returns>
    public static EditionType[] Create()
    {
        return new[]
        {
            T(
                "directors",
                "#ffc857",
                new[] { "directors cut", "director cut", "directors edition", "directors version", "version du realisateur", "montage du realisateur", "montaje del director", "version del director", "versione del regista", "versao do diretor", "versao do realizador" },
                "Director's Cut", "Director's Cut", "Director's Cut", "Montaje del director", "Director's Cut", "Versão do diretor", "Director's Cut"),
            T(
                "extended",
                "#4fc3f7",
                new[] { "extended cut", "extended edition", "extended version", "extended", "version longue", "langfassung", "version extendida", "versione estesa", "versao estendida", "versao alargada", "uitgebreide versie" },
                "Extended Cut", "Version longue", "Langfassung", "Versión extendida", "Versione estesa", "Versão estendida", "Uitgebreide versie"),
            T(
                "theatrical",
                "#cfd8dc",
                new[] { "theatrical cut", "theatrical version", "theatrical edition", "theatrical", "version cinema", "kinofassung", "version de cines", "versione cinematografica", "versao de cinema", "bioscoopversie" },
                "Theatrical Cut", "Version cinéma", "Kinofassung", "Versión de cines", "Versione cinematografica", "Versão de cinema", "Bioscoopversie"),
            T(
                "unrated",
                "#ff6b6b",
                new[] { "unrated", "non censure", "non censuree", "version non censuree", "sin censura", "non censurata", "sem censura", "ongecensureerd" },
                "Unrated", "Non censurée", "Unrated", "Sin censura", "Non censurata", "Sem censura", "Ongecensureerd"),
            T(
                "uncut",
                "#ff9f43",
                new[] { "uncut", "version integrale", "ungeschnitten", "version integra", "versione integrale", "versao integral", "ongesneden" },
                "Uncut", "Version intégrale", "Ungeschnitten", "Versión íntegra", "Versione integrale", "Versão integral", "Ongesneden"),
            T(
                "final",
                "#e6ee9c",
                new[] { "final cut", "montage final", "montaje final", "corte final" },
                "Final Cut", "Montage final", "Final Cut", "Montaje final", "Final Cut", "Corte final", "Final Cut"),
            T(
                "ultimate",
                "#69f0ae",
                new[] { "ultimate cut", "ultimate edition", "edition ultime", "edicion definitiva", "edizione definitiva", "edicao definitiva" },
                "Ultimate Edition", "Édition ultime", "Ultimate Edition", "Edición definitiva", "Edizione definitiva", "Edição definitiva", "Ultieme editie"),
            T(
                "international",
                "#a1887f",
                new[] { "international cut", "international version", "international edition", "version internationale", "internationale fassung", "version internacional", "versione internazionale", "versao internacional", "internationale versie" },
                "International Cut", "Version internationale", "Internationale Fassung", "Versión internacional", "Versione internazionale", "Versão internacional", "Internationale versie"),
            T(
                "alternate",
                "#ce93d8",
                new[] { "alternate cut", "alternative cut", "alternate version", "alternative version", "version alternative", "alternative fassung", "version alternativa", "versione alternativa", "versao alternativa", "alternatieve versie" },
                "Alternate Cut", "Version alternative", "Alternative Fassung", "Versión alternativa", "Versione alternativa", "Versão alternativa", "Alternatieve versie"),
            T(
                "special",
                "#f48fb1",
                new[] { "special edition", "edition speciale", "edicion especial", "edizione speciale", "edicao especial", "speciale editie" },
                "Special Edition", "Édition spéciale", "Special Edition", "Edición especial", "Edizione speciale", "Edição especial", "Speciale editie"),
            T(
                "anniversary",
                "#fff59d",
                new[] { "anniversary edition", "anniversary", "edition anniversaire", "jubilaumsedition", "edicion aniversario", "edizione anniversario", "edicao de aniversario", "jubileumeditie" },
                "Anniversary Edition", "Édition anniversaire", "Jubiläumsedition", "Edición aniversario", "Edizione anniversario", "Edição de aniversário", "Jubileumeditie"),
            T(
                "remastered",
                "#80cbc4",
                new[] { "remastered", "remaster", "remasterise", "remasterisee", "remasterisé", "remasterizada", "rimasterizzata", "rimasterizzato", "geremasterd" },
                "Remastered", "Remasterisé", "Remastered", "Remasterizada", "Rimasterizzata", "Remasterizada", "Geremasterd"),
            T(
                "imax",
                "#82b1ff",
                new[] { "imax edition", "imax" },
                "IMAX", "IMAX", "IMAX", "IMAX", "IMAX", "IMAX", "IMAX"),
        };
    }

    /// <summary>
    /// Gets a built-in type by key, or null.
    /// </summary>
    /// <param name="key">Type key.</param>
    /// <returns>A fresh copy of the type, or null.</returns>
    public static EditionType? Find(string key)
    {
        return Create().FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets the keys of the built-in types.
    /// </summary>
    public static IReadOnlyCollection<string> Keys { get; } = Create().Select(t => t.Key).ToArray();

    private static EditionType T(string key, string color, string[] keywords, params string[] labels)
    {
        return new EditionType
        {
            Key = key,
            Color = color,
            Keywords = keywords,
            Labels = Languages.Select((lang, i) => new EditionLabel { Language = lang, Text = labels[i] }).ToArray()
        };
    }
}
