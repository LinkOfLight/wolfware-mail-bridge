using System.Reflection;

namespace WolfWare.MailBridge.Core;

public static class MailBridgeMetadata
{
    public const string ProductName = "WolfWare Mail Bridge";
    public const string Slug = "wolfware-mail-bridge";
    public const string Company = "AM Web Software y Marketing S.L. (WolfWare Technology)";
    public const string OfficialWebsiteUrl = "https://www.wolfware.pro";

    public static string Version { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        string? info = typeof(MailBridgeMetadata)
            .Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
        {
            int plusIndex = info.IndexOf('+', StringComparison.Ordinal);
            string clean = plusIndex > 0 ? info[..plusIndex] : info;
            if (!string.IsNullOrWhiteSpace(clean))
            {
                return clean;
            }
        }

        return typeof(MailBridgeMetadata).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
    }
}
