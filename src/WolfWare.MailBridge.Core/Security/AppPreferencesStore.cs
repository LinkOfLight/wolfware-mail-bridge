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
    AppThemePreference Theme = AppThemePreference.System,
    bool IsAiAccessPaused = false,
    bool WebMcpEnabled = false,
    int WebMcpPort = AppPreferencesStore.DefaultWebMcpPort,
    bool RestrictOutgoingAttachmentsToFolder = false,
    string? OutgoingAttachmentsDirectory = null,
    string? WebMcpPublicBaseUrl = null)
{
    public int EffectiveWebMcpPort => AppPreferencesStore.NormalizeWebMcpPort(WebMcpPort);
}

public sealed class AppPreferencesStore
{
    public const int DefaultWebMcpPort = 38421;
    public const int MinWebMcpPort = 1024;
    public const int MaxWebMcpPort = 65535;

    public static int NormalizeWebMcpPort(int port) =>
        port is >= MinWebMcpPort and <= MaxWebMcpPort ? port : DefaultWebMcpPort;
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
            return LoadStrict();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            return new AppPreferences();
        }
    }

    /// <summary>
    /// Carga fail-closed para guardias de seguridad MCP (Kill-Switch y restricciones de adjuntos):
    /// nunca degrada silenciosamente a defaults permisivos si el archivo existe pero no puede leerse.
    /// </summary>
    public AppPreferences LoadStrict() =>
        NamedMutexGuard.Execute(
            _paths.PreferencesMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                if (!File.Exists(PreferencesPath))
                {
                    return new AppPreferences();
                }

                string json = AtomicFileStorage.ReadAllTextShared(PreferencesPath);
                return JsonSerializer.Deserialize<AppPreferences>(json, JsonOptions)
                    ?? throw new InvalidOperationException(AppLocalization.Get("Store_PrefsMutexTimeout"));
            });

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
