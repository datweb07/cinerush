using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using CineRush.Application.Common.Interfaces;

namespace CineRush.Application.Common.Localization;

/// <summary>
/// Loads fixed UI message catalogs from <c>messages/{lang}/*.json</c> at startup into immutable frozen dictionaries.
/// Nested JSON objects are flattened into dot-separated keys (e.g. <c>nav.movies</c>).
/// </summary>
public sealed class JsonMessageLocalizer : IMessageLocalizer
{
    public const string DefaultLanguage = "vi";
    private static readonly string[] Supported = ["vi", "en"];

    private readonly FrozenDictionary<string, FrozenDictionary<string, string>> _catalogs;

    public JsonMessageLocalizer(string messagesRootPath)
    {
        var catalogs = new Dictionary<string, FrozenDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var lang in Supported)
        {
            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var langDir = Path.Combine(messagesRootPath, lang);

            if (Directory.Exists(langDir))
            {
                foreach (var file in Directory.GetFiles(langDir, "*.json", SearchOption.AllDirectories)
                             .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    using var stream = File.OpenRead(file);
                    using var doc = JsonDocument.Parse(stream);
                    FlattenElement(doc.RootElement, prefix: null, merged);
                }
            }

            catalogs[lang] = merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }

        _catalogs = catalogs.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public string CurrentLanguage => NormalizeLanguage(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    public IReadOnlyList<string> SupportedLanguages => Supported;

    public string this[string key] => GetForLanguage(CurrentLanguage, key);

    public string Format(string key, params object[] args)
    {
        var template = this[key];
        if (args.Length == 0)
            return template;

        try
        {
            return string.Format(CultureInfo.CurrentUICulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public string GetForLanguage(string language, string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;

        var normalized = NormalizeLanguage(language);
        if (_catalogs.TryGetValue(normalized, out var langCatalog) && langCatalog.TryGetValue(key, out var value))
            return value;

        if (!string.Equals(normalized, DefaultLanguage, StringComparison.OrdinalIgnoreCase) &&
            _catalogs.TryGetValue(DefaultLanguage, out var fallbackCatalog) &&
            fallbackCatalog.TryGetValue(key, out var fallbackValue))
        {
            return fallbackValue;
        }

        return key;
    }

    public IReadOnlyDictionary<string, string> GetCatalog(string language)
    {
        var normalized = NormalizeLanguage(language);
        return _catalogs.TryGetValue(normalized, out var catalog)
            ? catalog
            : FrozenDictionary<string, string>.Empty;
    }

    public static string NormalizeLanguage(string? cultureOrLang)
    {
        if (string.IsNullOrWhiteSpace(cultureOrLang))
            return DefaultLanguage;

        var trimmed = cultureOrLang.Trim();
        var dashIdx = trimmed.IndexOf('-');
        var twoLetter = (dashIdx > 0 ? trimmed[..dashIdx] : trimmed).ToLowerInvariant();

        return Supported.Contains(twoLetter, StringComparer.OrdinalIgnoreCase)
            ? twoLetter
            : DefaultLanguage;
    }

    public static string ToCultureCode(string? cultureOrLang) =>
        NormalizeLanguage(cultureOrLang) == "en" ? "en-US" : "vi-VN";

    private static void FlattenElement(JsonElement element, string? prefix, Dictionary<string, string> target)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}.{property.Name}";
                    FlattenElement(property.Value, key, target);
                }
                break;

            case JsonValueKind.String:
                if (!string.IsNullOrEmpty(prefix))
                {
                    target[prefix] = element.GetString() ?? string.Empty;
                }
                break;

            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                if (!string.IsNullOrEmpty(prefix))
                {
                    target[prefix] = element.ToString();
                }
                break;
        }
    }
}
