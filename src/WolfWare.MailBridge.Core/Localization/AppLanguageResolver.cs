using System.Globalization;

namespace WolfWare.MailBridge.Core.Localization;

public enum AppLanguage
{
    English = 0,
    Spanish = 1,
}

public enum AppLanguagePreference
{
    Auto = 0,
    Spanish = 1,
    English = 2,
}

public static class AppLanguageResolver
{
    private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es");
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en");

    public static AppLanguage Resolve(AppLanguagePreference preference, string? systemPrimaryLanguageTag = null)
    {
        return preference switch
        {
            AppLanguagePreference.Spanish => AppLanguage.Spanish,
            AppLanguagePreference.English => AppLanguage.English,
            _ => ResolveFromLanguageTag(systemPrimaryLanguageTag ?? GetSystemPrimaryLanguageTag()),
        };
    }

    public static AppLanguage ResolveFromLanguageTag(string? languageTag)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
        {
            return AppLanguage.English;
        }

        string normalized = languageTag.Trim();
        if (normalized.Equals("es", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("es-", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("es_", StringComparison.OrdinalIgnoreCase))
        {
            return AppLanguage.Spanish;
        }

        return AppLanguage.English;
    }

    public static CultureInfo GetCulture(AppLanguage language) =>
        language == AppLanguage.Spanish ? SpanishCulture : EnglishCulture;

    public static string GetSystemPrimaryLanguageTag()
    {
        string currentUi = CultureInfo.CurrentUICulture.Name;
        if (!string.IsNullOrWhiteSpace(currentUi))
        {
            return currentUi;
        }

        return CultureInfo.InstalledUICulture.Name;
    }
}
