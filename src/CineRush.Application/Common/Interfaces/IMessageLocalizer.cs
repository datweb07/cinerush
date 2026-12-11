namespace CineRush.Application.Common.Interfaces;

/// <summary>
/// Resolves localized fixed UI strings from JSON message catalogs (messages/vi/*.json, messages/en/*.json).
/// </summary>
public interface IMessageLocalizer
{
    /// <summary>
    /// Current two-letter UI language code ("vi" or "en").
    /// </summary>
    string CurrentLanguage { get; }

    /// <summary>
    /// Supported two-letter UI language codes.
    /// </summary>
    IReadOnlyList<string> SupportedLanguages { get; }

    /// <summary>
    /// Gets the localized string for <paramref name="key"/> in the current UI culture,
    /// falling back to Vietnamese ("vi") and finally to the raw key if not found.
    /// </summary>
    string this[string key] { get; }

    /// <summary>
    /// Gets and formats the localized string for <paramref name="key"/> with composite format arguments.
    /// </summary>
    string Format(string key, params object[] args);

    /// <summary>
    /// Gets the localized string for an explicit two-letter language code ("vi" or "en").
    /// </summary>
    string GetForLanguage(string language, string key);

    /// <summary>
    /// Returns all keys loaded for a given language (useful for parity checks and client hydration).
    /// </summary>
    IReadOnlyDictionary<string, string> GetCatalog(string language);
}
