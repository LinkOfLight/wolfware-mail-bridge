using System.Text.Json;
using System.Text.Json.Serialization;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public enum AppBackdropPreference
{
    MicaAlt = 0,
    Mica = 1,
    Acrylic = 2,
}

public enum AppThemePreference
{
    System = 0,
    Light = 1,
    Dark = 2,
}

public sealed record AppPreferences(
    bool MinimizeToTrayOnClose = true,
    AppLanguagePreference Language = AppLanguagePreference.Auto,
    AppBackdropPreference Backdrop = AppBackdropPreference.MicaAlt,
    AppThemePreference Theme = AppThemePreference.System);

public sealed class AppPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly AppDataPaths _paths;

    public AppPreferencesStore(AppDataPaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    }

    private string PreferencesPath => Path.Combine(_paths.RootDirectory, "preferences.json");

    public AppPreferences Load()
    {
        try
        {
            return NamedMutexGuard.Execute(
                _paths.PreferencesMutexName,
                AppLocalization.Get("Store_PrefsMutexTimeout"),
                () =>
                {
                    if (!File.Exists(PreferencesPath))
                    {
                        return new AppPreferences();
                    }

                    string json = AtomicFileStorage.ReadAllTextShared(PreferencesPath);
                    return JsonSerializer.Deserialize<AppPreferences>(json, JsonOptions) ?? new AppPreferences();
                });
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            return new AppPreferences();
        }
    }

    public void Save(AppPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        NamedMutexGuard.Execute(
            _paths.PreferencesMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                _paths.EnsureDirectories();
                string json = JsonSerializer.Serialize(preferences, JsonOptions);
                AtomicFileStorage.WriteTextAtomically(PreferencesPath, json, restrictAcl: true);
                return true;
            });
    }
}
