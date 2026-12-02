using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Versionist.Editions;

/// <summary>
/// An edition set by the administrator for one file.
/// </summary>
public class EditionOverride
{
    /// <summary>
    /// Gets or sets the type key, <see cref="DefaultEditions.CustomKey"/> for free text,
    /// or <see cref="DefaultEditions.NoneKey"/> for "no edition".
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the free text (custom key only).
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets an optional colour replacing the type's colour for this file.
    /// </summary>
    public string? Color { get; set; }
}

/// <summary>
/// Stores the administrator's edition choices in a JSON file, keyed by media file path so that
/// they survive library rescans (item ids can change, paths do not).
/// </summary>
public class EditionOverrideStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _filePath;
    private readonly ILogger<EditionOverrideStore>? _logger;
    private Dictionary<string, EditionOverride>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditionOverrideStore"/> class.
    /// </summary>
    /// <param name="filePath">JSON file path.</param>
    /// <param name="logger">Logger.</param>
    public EditionOverrideStore(string filePath, ILogger<EditionOverrideStore>? logger = null)
    {
        _filePath = filePath;
        _logger = logger;
    }

    /// <summary>
    /// Gets the override of a file.
    /// </summary>
    /// <param name="mediaPath">Media file path.</param>
    /// <returns>The override, or null.</returns>
    public EditionOverride? Get(string? mediaPath)
    {
        if (string.IsNullOrEmpty(mediaPath))
        {
            return null;
        }

        lock (_lock)
        {
            return Load().TryGetValue(mediaPath, out var value) ? value : null;
        }
    }

    /// <summary>
    /// Sets (or, with null, removes) the override of a file.
    /// </summary>
    /// <param name="mediaPath">Media file path.</param>
    /// <param name="value">The override, or null to return to automatic detection.</param>
    public void Set(string mediaPath, EditionOverride? value)
    {
        lock (_lock)
        {
            var map = Load();
            if (value is null)
            {
                map.Remove(mediaPath);
            }
            else
            {
                map[mediaPath] = value;
            }

            Save(map);
        }
    }

    /// <summary>
    /// Gets a copy of all overrides.
    /// </summary>
    /// <returns>Overrides by path.</returns>
    public IReadOnlyDictionary<string, EditionOverride> GetAll()
    {
        lock (_lock)
        {
            return new Dictionary<string, EditionOverride>(Load(), StringComparer.OrdinalIgnoreCase);
        }
    }

    private Dictionary<string, EditionOverride> Load()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var map = new Dictionary<string, EditionOverride>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(_filePath))
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, EditionOverride>>(File.ReadAllText(_filePath));
                if (loaded is not null)
                {
                    foreach (var (path, value) in loaded)
                    {
                        map[path] = value;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger?.LogError(ex, "Versionist: cannot read {Path}", _filePath);
        }

        _cache = map;
        return map;
    }

    private void Save(Dictionary<string, EditionOverride> map)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Write then move, so that a crash never leaves a truncated file.
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(map, JsonOptions));
        File.Move(tmp, _filePath, true);
    }
}
