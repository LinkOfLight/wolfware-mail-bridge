using System.Globalization;
using System.Resources;

namespace WolfWare.MailBridge.Core.Localization;

public static class AppLocalization
{
    private static readonly ResourceManager Resources = new(
        "WolfWare.MailBridge.Core.Localization.BridgeResources",
        typeof(AppLocalization).Assembly);

    private static readonly Lock SyncLock = new();

    private static AppLanguagePreference _currentPreference = AppLanguagePreference.Auto;
    private static AppLanguage _currentLanguage = AppLanguageResolver.Resolve(AppLanguagePreference.Auto);

    public static event EventHandler? LanguageChanged;

    public static AppLanguage CurrentLanguage
    {
        get
        {
            lock (SyncLock)
            {
                return _currentLanguage;
            }
        }
    }

    public static CultureInfo CurrentCulture => AppLanguageResolver.GetCulture(CurrentLanguage);

    public static AppLanguage Configure(AppLanguagePreference preference, string? systemPrimaryLanguageTag = null)
    {
        AppLanguage resolved = AppLanguageResolver.Resolve(preference, systemPrimaryLanguageTag);
        bool changed;

        lock (SyncLock)
        {
            changed = _currentPreference != preference || _currentLanguage != resolved;
            _currentPreference = preference;
            _currentLanguage = resolved;
        }

        if (changed)
        {
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        return resolved;
    }

    public static string Get(string key, AppLanguage? language = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        CultureInfo culture = AppLanguageResolver.GetCulture(language ?? CurrentLanguage);
        return Resources.GetString(key, culture)
            ?? throw new KeyNotFoundException($"Missing localization resource key '{key}'.");
    }

    public static string Format(string key, params object?[] args) =>
        Format(key, language: null, args);

    public static string Format(string key, AppLanguage? language, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        AppLanguage effective = language ?? CurrentLanguage;
        CultureInfo culture = AppLanguageResolver.GetCulture(effective);
        string template = Get(key, effective);
        return string.Format(culture, template, args);
    }
}
