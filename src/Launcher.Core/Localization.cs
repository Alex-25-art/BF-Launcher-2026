using System.Globalization;

namespace Launcher.Core;

public sealed record LanguageOption(string Code, string NativeName, string Flag);

public static partial class Localization
{
    public const string DefaultCode = "ru_RU";

    public static readonly IReadOnlyList<LanguageOption> Languages = new[]
    {
        new LanguageOption("cs_CZ", "Čeština", "cz"),
        new LanguageOption("en_US", "English", "us"),
        new LanguageOption("fr_FR", "Français", "fr"),
        new LanguageOption("ru_RU", "Русский", "ru"),
        new LanguageOption("de_DE", "Deutsch", "de"),
        new LanguageOption("cn_CN", "中文", "cn"),
        new LanguageOption("es_ES", "Español", "es"),
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Translations = CreateAll();

    public static string Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return DefaultCode;
        var trimmed = code.Trim();
        foreach (var lang in Languages)
            if (string.Equals(lang.Code, trimmed, StringComparison.OrdinalIgnoreCase)) return lang.Code;
        var prefix = trimmed.Split('_', '-')[0];
        foreach (var lang in Languages)
            if (string.Equals(lang.Code.Split('_')[0], prefix, StringComparison.OrdinalIgnoreCase)) return lang.Code;
        return DefaultCode;
    }

    public static bool HasTranslation(string? code, string key)
    {
        var lang = Normalize(code);
        return Translations.TryGetValue(lang, out var map) && map.ContainsKey(key);
    }

    public static string T(string? code, string key)
    {
        var lang = Normalize(code);
        if (Translations.TryGetValue(lang, out var map) && map.TryGetValue(key, out var value)) return value;
        if (Translations.TryGetValue("en_US", out var en) && en.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    public static string F(string? code, string key, params object[] args)
    {
        return string.Format(CultureInfo.InvariantCulture, T(code, key), args);
    }

    private static Dictionary<string, Dictionary<string, string>> CreateAll()
    {
        var map = new Dictionary<string, Dictionary<string, string>>
        {
            ["cs_CZ"] = CreateCs(),
            ["en_US"] = CreateEn(),
            ["fr_FR"] = CreateFr(),
            ["ru_RU"] = CreateRu(),
            ["de_DE"] = CreateDe(),
            ["cn_CN"] = CreateCn(),
            ["es_ES"] = CreateEs(),
        };
        ApplyExtraTranslations(map);
        return map;
    }
}
