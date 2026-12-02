using System.Globalization;
using Jellyfin.Plugin.Versionist.Api;
using Jellyfin.Plugin.Versionist.Configuration;
using Jellyfin.Plugin.Versionist.Editions;
using Jellyfin.Plugin.Versionist.Web;

namespace Jellyfin.Plugin.Versionist.Tests;

public class DetectorTests
{
    private static readonly EditionCatalog Catalog = new(null);

    [Theory]
    [InlineData(@"C:\Movies\A Knight's Tale (2001) - Theatrical Cut MULTi VFI 2160p 10bit 4KLight DV HDR BluRay TrueHD 7.1 Atmos x265-QTZ.mkv", "theatrical")]
    [InlineData(@"C:\Movies\A Knight's Tale (2001) - Extended Cut MULTi VFI 2160p 10bit 4KLight DV HDR BluRay TrueHD 7.1 Atmos x265-QTZ.mkv", "extended")]
    [InlineData(@"C:\Movies\Conan the Barbarian (1982) REPACK International Cut MULTi VFI 2160p x265-QTZ.mkv", "international")]
    [InlineData(@"/movies/Kingdom.of.Heaven.2005.Directors.Cut.1080p.BluRay.x264.mkv", "directors")]
    [InlineData(@"/movies/Aliens (1986) - Director's Cut.mkv", "directors")]
    [InlineData(@"/movies/Le Seigneur des anneaux (2001) - Version longue.mkv", "extended")]
    [InlineData(@"/movies/Das Boot (1981) Langfassung.mkv", "extended")]
    [InlineData(@"/movies/Blade Runner (1982) - The Final Cut.mkv", "final")]
    [InlineData(@"/movies/American Pie (1999) UNRATED.mkv", "unrated")]
    [InlineData(@"/movies/Apocalypse Now (1979) Remastered.mkv", "remastered")]
    [InlineData(@"/movies/Dune (2021) IMAX.mkv", "imax")]
    [InlineData(@"/movies/Avatar (2009) - Version cinéma.mkv", "theatrical")]
    [InlineData(@"/movies/Watchmen (2009) Ultimate Cut.mkv", "ultimate")]
    public void Detects_keywords(string path, string expected)
    {
        Assert.Equal(expected, EditionDetector.Detect(path, Catalog)?.Key);
    }

    [Theory]
    [InlineData(@"/movies/Uncut Gems (2019).mkv")]
    [InlineData(@"/movies/The Final Cut (2004) 1080p.mkv")]
    [InlineData(@"/movies/Inception (2010) 2160p HDR.mkv")]
    [InlineData(@"/movies/Special Forces (2011).mkv")]
    public void Ignores_titles_and_plain_files(string path)
    {
        Assert.Null(EditionDetector.Detect(path, Catalog));
    }

    [Fact]
    public void Year_in_parentheses_wins_over_a_number_in_the_title()
    {
        Assert.Equal(" - Extended Cut", EditionDetector.AfterYear("1917 (2019) - Extended Cut"));
        Assert.Equal("extended", EditionDetector.Detect("/m/1917 (2019) - Extended Cut.mkv", Catalog)?.Key);
    }

    [Fact]
    public void Plex_edition_tag_wins()
    {
        var known = EditionDetector.Detect("/m/Alien (1979) {edition-Director's Cut} Theatrical.mkv", Catalog);
        Assert.Equal(new DetectedEdition("directors", null), known);

        var custom = EditionDetector.Detect("/m/Alien (1979) {edition-Workprint 1978}.mkv", Catalog);
        Assert.Equal(new DetectedEdition(DefaultEditions.CustomKey, "Workprint 1978"), custom);

        var inFolder = EditionDetector.Detect("/m/Alien (1979) {edition-Extended}/Alien.mkv", Catalog);
        Assert.Equal("extended", inFolder?.Key);
    }

    [Fact]
    public void Earliest_keyword_wins()
    {
        Assert.Equal("extended", EditionDetector.Detect("/m/Movie (2000) Extended Directors Cut.mkv", Catalog)?.Key);
        Assert.Equal("directors", EditionDetector.Detect("/m/Movie (2000) Directors Cut Extended.mkv", Catalog)?.Key);
    }

    [Fact]
    public void Disabled_types_are_not_detected()
    {
        var types = DefaultEditions.Create();
        types.First(t => t.Key == "extended").Enabled = false;
        var catalog = new EditionCatalog(new PluginConfiguration { EditionTypes = types });
        Assert.Null(EditionDetector.Detect("/m/Movie (2000) Extended.mkv", catalog));
    }

    [Fact]
    public void Custom_types_and_keywords_are_detected()
    {
        var custom = new EditionType { Key = "redux", Color = "#ffffff", Keywords = new[] { "Redux" } };
        var catalog = new EditionCatalog(new PluginConfiguration { EditionTypes = new[] { custom } });
        Assert.Equal("redux", EditionDetector.Detect("/m/Apocalypse Now (1979) Redux.mkv", catalog)?.Key);

        // Built-in types are still there.
        Assert.Equal("extended", EditionDetector.Detect("/m/Movie (2000) Extended.mkv", catalog)?.Key);
    }

    [Fact]
    public void Normalize_ignores_case_accents_and_punctuation()
    {
        Assert.Equal(" directors cut ", EditionDetector.Normalize("DIRECTOR'S.CUT"));
        Assert.Equal(" version cinema ", EditionDetector.Normalize("Version_Cinéma"));
    }
}

public class CatalogTests
{
    [Theory]
    [InlineData("fr", "Version longue")]
    [InlineData("fr-FR", "Version longue")]
    [InlineData("FR_ca", "Version longue")]
    [InlineData("de", "Langfassung")]
    [InlineData("es", "Versión extendida")]
    [InlineData("it", "Versione estesa")]
    [InlineData("pt-BR", "Versão estendida")]
    [InlineData("nl", "Uitgebreide versie")]
    [InlineData("en", "Extended Cut")]
    [InlineData("ja", "Extended Cut")]
    [InlineData(null, "Extended Cut")]
    public void Labels_fall_back_to_base_language_then_english(string? lang, string expected)
    {
        var catalog = new EditionCatalog(null);
        Assert.Equal(expected, catalog.GetLabel(catalog.Get("extended")!, lang));
    }

    [Fact]
    public void Every_built_in_type_has_every_built_in_language()
    {
        foreach (var type in DefaultEditions.Create())
        {
            foreach (var lang in DefaultEditions.Languages)
            {
                Assert.Contains(type.Labels, l => l.Language == lang && !string.IsNullOrWhiteSpace(l.Text));
            }
        }
    }

    [Fact]
    public void Added_language_and_configured_label_are_used()
    {
        var extended = new EditionType
        {
            Key = "extended",
            Color = "#123456",
            Keywords = new[] { "extended" },
            Labels = new[] { new EditionLabel { Language = "pl", Text = "Wersja rozszerzona" } }
        };
        var catalog = new EditionCatalog(new PluginConfiguration { EditionTypes = new[] { extended }, ExtraLanguages = new[] { "ru" } });

        Assert.Equal("Wersja rozszerzona", catalog.GetLabel(catalog.Get("extended")!, "pl-PL"));
        // Built-in translations not overridden by the configuration remain.
        Assert.Equal("Version longue", catalog.GetLabel(catalog.Get("extended")!, "fr"));
        Assert.Contains("pl", catalog.Languages);
        Assert.Contains("ru", catalog.Languages);
        Assert.Equal("#123456", catalog.GetColor(catalog.Get("extended")));
    }

    [Theory]
    [InlineData("#101010")]
    [InlineData("#202020")]
    public void Default_colours_are_readable_on_dark_backgrounds(string background)
    {
        foreach (var type in DefaultEditions.Create())
        {
            var ratio = Contrast(type.Color, background);
            Assert.True(ratio >= 4.5, $"{type.Key} {type.Color} on {background}: {ratio:F2}");
        }

        Assert.True(Contrast(DefaultEditions.CustomColor, background) >= 4.5);
    }

    private static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var c = int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }
}

public class ResolverTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "versionist-tests-" + Guid.NewGuid().ToString("N"), "overrides.json");
    private readonly EditionCatalog _catalog = new(null);

    public void Dispose()
    {
        var dir = Path.GetDirectoryName(_file)!;
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Override_wins_and_persists()
    {
        const string path = @"C:\Movies\Movie (2000) Extended.mkv";
        var store = new EditionOverrideStore(_file);
        Assert.Equal("extended", EditionResolver.Resolve(path, _catalog, store)?.Key);
        Assert.False(EditionResolver.Resolve(path, _catalog, store)!.IsManual);

        store.Set(path, new EditionOverride { Key = "directors", Color = "#ff0000" });

        // A new store reads the file back; paths are case-insensitive.
        var reloaded = new EditionOverrideStore(_file);
        var resolved = EditionResolver.Resolve(path.ToUpperInvariant(), _catalog, reloaded);
        Assert.Equal("directors", resolved?.Key);
        Assert.Equal("#ff0000", resolved?.Color);
        Assert.True(resolved?.IsManual);

        reloaded.Set(path, null);
        Assert.Equal("extended", EditionResolver.Resolve(path, _catalog, new EditionOverrideStore(_file))?.Key);
    }

    [Fact]
    public void None_and_custom_overrides()
    {
        const string path = "/m/Movie (2000) Extended.mkv";
        var store = new EditionOverrideStore(_file);

        store.Set(path, new EditionOverride { Key = DefaultEditions.NoneKey });
        Assert.Null(EditionResolver.Resolve(path, _catalog, store));

        store.Set(path, new EditionOverride { Key = DefaultEditions.CustomKey, Text = "Version TV" });
        var custom = EditionResolver.Resolve(path, _catalog, store);
        Assert.Equal("Version TV", custom?.GetLabel(_catalog, "fr"));
        Assert.Equal(DefaultEditions.CustomColor, custom?.Color);
    }

    [Fact]
    public void Override_of_a_deleted_type_falls_back_to_detection()
    {
        const string path = "/m/Movie (2000) Extended.mkv";
        var store = new EditionOverrideStore(_file);
        store.Set(path, new EditionOverride { Key = "redux" });
        Assert.Equal("extended", EditionResolver.Resolve(path, _catalog, store)?.Key);
    }
}

public class ApiHelperTests
{
    [Theory]
    [InlineData("MediaBrowser Client=\"Jellyfin Web\", Device=\"Firefox\", DeviceId=\"x\", Version=\"12.4.0\", Token=\"abc\"", "Jellyfin Web")]
    [InlineData("MediaBrowser Device=\"TV\", Client=\"Android%20TV\", Token=\"abc\"", "Android TV")]
    [InlineData("MediaBrowser Token=\"abc\"", null)]
    [InlineData("", null)]
    public void Parses_client_name(string header, string? expected)
    {
        Assert.Equal(expected, TitleSuffixFilter.ParseClient(header));
    }

    [Fact]
    public void Rich_clients_are_matched_case_insensitively()
    {
        var rich = new PluginConfiguration().RichClients;
        Assert.True(TitleSuffixFilter.IsRichClient("jellyfin web", rich));
        Assert.True(TitleSuffixFilter.IsRichClient("Jellyfin Media Player", rich));

        // Phone apps that wrap the web app: they show the coloured label, so no suffix.
        Assert.True(TitleSuffixFilter.IsRichClient("Jellyfin Android", rich));
        Assert.True(TitleSuffixFilter.IsRichClient("Jellyfin iOS", rich));

        // Native apps: suffix.
        Assert.False(TitleSuffixFilter.IsRichClient("Android TV", rich));
        Assert.False(TitleSuffixFilter.IsRichClient("Jellyfin Android TV", rich));
        Assert.False(TitleSuffixFilter.IsRichClient("Kodi", rich));
        Assert.False(TitleSuffixFilter.IsRichClient("Wholphin", rich));
        Assert.False(TitleSuffixFilter.IsRichClient(null, rich));
    }

    [Theory]
    [InlineData("fr-FR,fr;q=0.9,en;q=0.8", "fr-FR")]
    [InlineData("de", "de")]
    [InlineData("*", null)]
    [InlineData(null, null)]
    public void Reads_first_accept_language(string? header, string? expected)
    {
        Assert.Equal(expected, TitleSuffixFilter.FirstLanguage(header));
    }

    [Fact]
    public void Suffix_is_not_added_twice()
    {
        Assert.Equal("Chevalier · Version longue", TitleSuffixFilter.AppendSuffix("Chevalier", " · ", "Version longue"));
        Assert.Equal("Chevalier · Version longue", TitleSuffixFilter.AppendSuffix("Chevalier · Version longue", " · ", "Version longue"));
    }

    [Theory]
    [InlineData("/web/index.html", "")]
    [InlineData("/web/", "")]
    [InlineData("/jellyfin/web/index.html", "/jellyfin")]
    [InlineData("/web/main.js", null)]
    [InlineData("/Items", null)]
    public void Recognizes_the_web_index(string path, string? expected)
    {
        Assert.Equal(expected, WebInjectionStartupFilter.GetIndexPrefix(path));
    }

    [Fact]
    public void Injects_once_before_head_end()
    {
        var html = "<html><head><title>x</title></head><body></body></html>";
        var once = WebInjectionStartupFilter.Inject(html, "/jf", "1.0");
        Assert.Contains("<script defer src=\"/jf/Versionist/client.js?v=1.0\"></script></head>", once);
        Assert.Equal(once, WebInjectionStartupFilter.Inject(once, "/jf", "1.0"));
    }
}
