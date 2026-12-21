using System.Text.RegularExpressions;
using System.Xml.Linq;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed partial class LocalizationTests
{
    [GeneratedRegex(@"\{(\d+)(?::[^}]+)?\}")]
    private static partial Regex FormatPlaceholderRegex();

    [GeneratedRegex(@"G\(""([^""]+)""\)")]
    private static partial Regex UiTextKeyRegex();

    [Theory]
    [InlineData("es", AppLanguage.Spanish)]
    [InlineData("es-ES", AppLanguage.Spanish)]
    [InlineData("es-MX", AppLanguage.Spanish)]
    [InlineData("es-AR", AppLanguage.Spanish)]
    [InlineData("es-419", AppLanguage.Spanish)]
    [InlineData("ES-co", AppLanguage.Spanish)]
    [InlineData("en", AppLanguage.English)]
    [InlineData("en-US", AppLanguage.English)]
    [InlineData("en-GB", AppLanguage.English)]
    [InlineData("fr-FR", AppLanguage.English)]
    [InlineData("de-DE", AppLanguage.English)]
    [InlineData("pt-BR", AppLanguage.English)]
    [InlineData("it-IT", AppLanguage.English)]
    [InlineData("ja-JP", AppLanguage.English)]
    [InlineData("", AppLanguage.English)]
    [InlineData(null, AppLanguage.English)]
    public void LanguageResolver_DetectsSpanishPrimaryLanguageAndFallsBackToEnglishForAllOthers(
        string? primaryLanguageTag,
        AppLanguage expected)
    {
        AppLanguage actual = AppLanguageResolver.Resolve(AppLanguagePreference.Auto, primaryLanguageTag);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void LanguageResolver_ExplicitPreferencesOverrideSystemLanguage()
    {
        Assert.Equal(AppLanguage.Spanish, AppLanguageResolver.Resolve(AppLanguagePreference.Spanish, "en-US"));
        Assert.Equal(AppLanguage.English, AppLanguageResolver.Resolve(AppLanguagePreference.English, "es-ES"));
        Assert.Equal(AppLanguage.Spanish, AppLanguageResolver.Resolve(AppLanguagePreference.Auto, "es-ES"));
        Assert.Equal(AppLanguage.English, AppLanguageResolver.Resolve(AppLanguagePreference.Auto, "fr-FR"));
    }

    [Fact]
    public void BridgeResources_HasCompleteKeyParityMatchingPlaceholdersAndRuntimeResolution()
    {
        string repoRoot = FindRepoRoot();
        string locDir = Path.Combine(repoRoot, "src", "WolfWare.MailBridge.Core", "Localization");
        Dictionary<string, string> enEntries = LoadResxEntries(Path.Combine(locDir, "BridgeResources.resx"));
        Dictionary<string, string> esEntries = LoadResxEntries(Path.Combine(locDir, "BridgeResources.es.resx"));

        Assert.NotEmpty(enEntries);
        Assert.Equal(enEntries.Count, esEntries.Count);

        foreach ((string key, string enValue) in enEntries)
        {
            Assert.True(esEntries.TryGetValue(key, out string? esValue), $"Falta la clave '{key}' en BridgeResources.es.resx.");
            Assert.False(string.IsNullOrWhiteSpace(enValue), $"Valor inglés vacío para '{key}'.");
            Assert.False(string.IsNullOrWhiteSpace(esValue), $"Valor castellano vacío para '{key}'.");

            string[] enPlaceholders = ExtractPlaceholderIndices(enValue);
            string[] esPlaceholders = ExtractPlaceholderIndices(esValue!);
            Assert.Equal(enPlaceholders, esPlaceholders);

            // Verificar resolución real en tiempo de ejecución desde ensamblado principal (EN) y satélite (ES)
            string runtimeEn = AppLocalization.Get(key, AppLanguage.English);
            string runtimeEs = AppLocalization.Get(key, AppLanguage.Spanish);
            Assert.Equal(enValue, runtimeEn);
            Assert.Equal(esValue, runtimeEs);
        }
    }

    [Fact]
    public void UiText_AllReferencedKeysExistInBothResxFiles()
    {
        string repoRoot = FindRepoRoot();
        string locDir = Path.Combine(repoRoot, "src", "WolfWare.MailBridge.Core", "Localization");
        Dictionary<string, string> enEntries = LoadResxEntries(Path.Combine(locDir, "BridgeResources.resx"));
        Dictionary<string, string> esEntries = LoadResxEntries(Path.Combine(locDir, "BridgeResources.es.resx"));

        string uiTextSource = File.ReadAllText(
            Path.Combine(repoRoot, "src", "WolfWare.MailBridge.App", "Platform", "UiText.cs"));

        MatchCollection matches = UiTextKeyRegex().Matches(uiTextSource);
        Assert.NotEmpty(matches);

        foreach (Match match in matches)
        {
            string key = match.Groups[1].Value;
            Assert.True(enEntries.ContainsKey(key), $"UiText referencia una clave ausente en EN: {key}");
            Assert.True(esEntries.ContainsKey(key), $"UiText referencia una clave ausente en ES: {key}");
        }
    }

    [Fact]
    public void CoreValidatorsAndPermissions_ProduceClearBusinessMessagesInSpanishAndEnglish()
    {
        WebmailUrlValidationResult webmailEs = WebmailUrlValidator.Validate("http://example.org", language: AppLanguage.Spanish);
        WebmailUrlValidationResult webmailEn = WebmailUrlValidator.Validate("http://example.org", language: AppLanguage.English);

        Assert.False(webmailEs.IsValid);
        Assert.False(webmailEn.IsValid);
        Assert.Contains("https://", webmailEs.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("https://", webmailEn.ErrorMessage, StringComparison.Ordinal);
        Assert.NotEqual(webmailEs.ErrorMessage, webmailEn.ErrorMessage);

        MailAccount readOnly = new(
            Id: "acc-ro",
            DisplayName: "Team",
            EmailAddress: "team@example.org",
            Domain: "example.org",
            Username: "team@example.org",
            Imap: new ServerEndpoint("imap.example.org", 993, MailSecurityMode.SslTls),
            Smtp: new ServerEndpoint("smtp.example.org", 465, MailSecurityMode.SslTls),
            Permissions: AccountPermissions.ReadOnlyPreset);

        PermissionDecision decisionEs = PermissionGuard.Evaluate(readOnly, MailOperationKind.Send, language: AppLanguage.Spanish);
        PermissionDecision decisionEn = PermissionGuard.Evaluate(readOnly, MailOperationKind.Send, language: AppLanguage.English);

        Assert.Equal(PermissionOutcome.Denied, decisionEs.Outcome);
        Assert.Equal(PermissionOutcome.Denied, decisionEn.Outcome);
        Assert.Contains("Solo lectura", decisionEs.Reason, StringComparison.Ordinal);
        Assert.Contains("Read-Only", decisionEn.Reason, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> LoadResxEntries(string path)
    {
        XDocument doc = XDocument.Load(path);
        return doc
            .Root!
            .Elements("data")
            .ToDictionary(
                e => e.Attribute("name")!.Value,
                e => e.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);
    }

    private static string[] ExtractPlaceholderIndices(string value) =>
        FormatPlaceholderRegex()
            .Matches(value)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WolfWare.MailBridge.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz de la solución WolfWare.MailBridge.sln.");
    }
}
