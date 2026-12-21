using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using MailKit.Security;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed class SecurityTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"wwmb-sec-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void LogScrubber_RedactsPasswordsTokensUrlsImapLoginAndKnownSecrets()
    {
        string pemStart = "-----" + "BEGIN RSA PRIVATE KEY" + "-----";
        string pemEnd = "-----" + "END RSA PRIVATE KEY" + "-----";
        string raw = $$"""
            Connecting imaps://usuario:SuperSecreta99!@mail.example.org
            Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9
            A001 LOGIN "usuario@example.org" "MiClavePrivada!"
            A002 LOGIN "usuario@example.org" "ClaveCon\"Comilla99"
            AUTHENTICATE PLAIN dXN1YXJpbwBjbGF2ZQ==
            AUTH PLAIN dXN1YXJpbwBjbGF2ZV9zbXRw
            AUTHENTICATE OAUTHBEARER dXN1YXJpb19vYXV0aA==
            AUTH SCRAM-SHA-256 c2NyYW1fc2VjcmV0bw==
            {"password":"OtraClave42","token":"tok_abc123456"}
            {"password":"O'Connor#2026!","secret":"Escaped\"Secret88!"}
            password="mi clave secreta con espacios"
            {{pemStart}}
            MIIEowIBAAKCAQEA12345
            {{pemEnd}}
            Literal: ClaveExplicita77
            """;

        string scrubbed = LogScrubber.Scrub(raw, "ClaveExplicita77");

        Assert.DoesNotContain("SuperSecreta99!", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("MiClavePrivada!", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("Comilla99", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("dXN1YXJpbwBjbGF2ZQ==", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("dXN1YXJpbwBjbGF2ZV9zbXRw", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("dXN1YXJpb19vYXV0aA==", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("c2NyYW1fc2VjcmV0bw==", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("OtraClave42", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("O'Connor#2026!", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret88!", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("mi clave secreta con espacios", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("tok_abc123456", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("MIIEowIBAAKCAQEA12345", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("ClaveExplicita77", scrubbed, StringComparison.Ordinal);
        Assert.Contains(LogScrubber.RedactedPlaceholder, scrubbed, StringComparison.Ordinal);

        // Anti-ReDoS: entrada patológica de 50 KB debe resolverse en tiempo lineal sin retroceso catastrófico
        string pathological = "password=" + new string('a', 50_000) + " LOGIN " + new string('"', 5000);
        string scrubbedPathological = LogScrubber.Scrub(pathological);
        Assert.Contains(LogScrubber.RedactedPlaceholder, scrubbedPathological, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://webmail.example.org/")]
    [InlineData("https://mail.example.net/roundcube/?_task=mail")]
    public void WebmailUrlValidator_AcceptsValidHttpsUrls(string url)
    {
        WebmailUrlValidationResult result = WebmailUrlValidator.Validate(url, allowPrivateHosts: false);

        Assert.True(result.IsValid);
        Assert.NotNull(result.NormalizedUri);
        Assert.Equal("https", result.NormalizedUri.Scheme);
    }

    [Theory]
    [InlineData("http://webmail.example.org/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("mailto:usuario@example.org")]
    [InlineData("https://user:pass@webmail.example.org/")]
    [InlineData("https://127.0.0.1/webmail")]
    [InlineData("https://192.168.1.20/webmail")]
    [InlineData("https://10.0.0.5/webmail")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://0.0.0.0/webmail")]
    [InlineData("https://[::]/webmail")]
    [InlineData("https://[ff02::1]/webmail")]
    [InlineData("https://[64:ff9b::127.0.0.1]/webmail")]
    [InlineData("https://[64:ff9b:1::127.0.0.1]/webmail")]
    [InlineData("https://[::127.0.0.1]/webmail")]
    [InlineData("https://[2002:7f00:1::1]/webmail")]
    [InlineData("https://[2001::1]/webmail")]
    [InlineData("https://[100::1]/webmail")]
    [InlineData("https://[2001:db8::1]/webmail")]
    [InlineData("https://198.18.0.1/webmail")]
    [InlineData("https://192.0.2.1/webmail")]
    [InlineData("https://localhost/webmail")]
    [InlineData("https://localhost./webmail")]
    [InlineData("https://intranet.local./webmail")]
    [InlineData("https://mail.internal/webmail")]
    [InlineData("https://router.home.arpa/webmail")]
    [InlineData("")]
    public void WebmailUrlValidator_RejectsUnsafeOrNonHttpsUrls(string url)
    {
        WebmailUrlValidationResult result = WebmailUrlValidator.Validate(url);

        Assert.False(result.IsValid);
        Assert.Null(result.NormalizedUri);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Theory]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://0.0.0.0/webmail")]
    [InlineData("https://[::]/webmail")]
    [InlineData("https://[fe80::1]/webmail")]
    [InlineData("https://[ff02::1]/webmail")]
    public void WebmailUrlValidator_AlwaysBlocksMetadataLinkLocalUnspecifiedAndMulticastEvenWhenPrivateAllowed(string url)
    {
        WebmailUrlValidationResult result = WebmailUrlValidator.Validate(url, allowPrivateHosts: true);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void HumanErrorMapper_ReturnsClearBusinessMessagesInSpanishAndEnglishWithoutRawExceptions()
    {
        string authEs = HumanErrorMapper.Map(new AuthenticationException("535 5.7.8 Error"), "SMTP", AppLanguage.Spanish);
        string tlsEs = HumanErrorMapper.Map(new SslHandshakeException("RemoteCertificateNameMismatch"), language: AppLanguage.Spanish);
        string hostEs = HumanErrorMapper.Map(new SocketException((int)SocketError.HostNotFound), language: AppLanguage.Spanish);
        string refusedEs = HumanErrorMapper.Map(new SocketException((int)SocketError.ConnectionRefused), language: AppLanguage.Spanish);
        string cryptoEs = HumanErrorMapper.Map(new CryptographicException("Key not valid"), language: AppLanguage.Spanish);

        Assert.Contains("Usuario o contraseña incorrectos", authEs, StringComparison.Ordinal);
        Assert.DoesNotContain("535", authEs, StringComparison.Ordinal);
        Assert.Contains("certificado de seguridad", tlsEs, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No se encontró el servidor", hostEs, StringComparison.Ordinal);
        Assert.Contains("rechazó la conexión", refusedEs, StringComparison.Ordinal);
        Assert.Contains("Windows", cryptoEs, StringComparison.Ordinal);

        string authEn = HumanErrorMapper.Map(new AuthenticationException("535 5.7.8 Error"), "SMTP", AppLanguage.English);
        string tlsEn = HumanErrorMapper.Map(new SslHandshakeException("RemoteCertificateNameMismatch"), language: AppLanguage.English);
        string hostEn = HumanErrorMapper.Map(new SocketException((int)SocketError.HostNotFound), language: AppLanguage.English);
        string refusedEn = HumanErrorMapper.Map(new SocketException((int)SocketError.ConnectionRefused), language: AppLanguage.English);
        string cryptoEn = HumanErrorMapper.Map(new CryptographicException("Key not valid"), language: AppLanguage.English);

        Assert.Contains("Incorrect email username or password", authEn, StringComparison.Ordinal);
        Assert.DoesNotContain("535", authEn, StringComparison.Ordinal);
        Assert.Contains("security certificate", tlsEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Could not find the mail server", hostEn, StringComparison.Ordinal);
        Assert.Contains("refused the connection", refusedEn, StringComparison.Ordinal);
        Assert.Contains("Windows", cryptoEn, StringComparison.Ordinal);
    }

    [Fact]
    public void DpapiCredentialProtector_RoundTripsAndEnforcesPurposeEntropyOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        DpapiCredentialProtector protector = new();
        const string secret = "ClaveUltraSegura#2026!";

        byte[] encrypted = protector.Protect(secret, "cuenta-demo-1");

        Assert.NotEmpty(encrypted);
        Assert.DoesNotContain(secret, System.Text.Encoding.UTF8.GetString(encrypted), StringComparison.Ordinal);
        Assert.Equal(secret, protector.Unprotect(encrypted, "cuenta-demo-1"));
        Assert.Equal(secret, protector.Unprotect(encrypted, "CUENTA-DEMO-1"));
        Assert.Throws<CryptographicException>(() => protector.Unprotect(encrypted, "otra-cuenta"));
    }

    [Fact]
    public void WindowsAclGuard_RestrictsDirectoryAndFileExclusivelyToCurrentUser()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        AppDataPaths paths = new(_tempRoot);
        paths.EnsureDirectories();
        string secretFile = Path.Combine(paths.SecretsDirectory, "acl-test.dpapi");
        File.WriteAllBytes(secretFile, [1, 2, 3, 4]);
        WindowsAclGuard.RestrictFileToCurrentUser(secretFile);

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        SecurityIdentifier currentUser = identity.User!;

        DirectorySecurity dirSecurity = new DirectoryInfo(paths.SecretsDirectory).GetAccessControl();
        Assert.True(dirSecurity.AreAccessRulesProtected);
        AuthorizationRuleCollection dirRules = dirSecurity.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        FileSystemAccessRule dirRule = Assert.Single(dirRules.Cast<FileSystemAccessRule>());
        Assert.Equal(currentUser, dirRule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, dirRule.AccessControlType);
        Assert.Equal(FileSystemRights.FullControl, dirRule.FileSystemRights);

        FileSecurity fileSecurity = new FileInfo(secretFile).GetAccessControl();
        Assert.True(fileSecurity.AreAccessRulesProtected);
        AuthorizationRuleCollection fileRules = fileSecurity.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        FileSystemAccessRule fileRule = Assert.Single(fileRules.Cast<FileSystemAccessRule>());
        Assert.Equal(currentUser, fileRule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, fileRule.AccessControlType);
        Assert.Equal(FileSystemRights.FullControl, fileRule.FileSystemRights);
    }

    [Fact]
    public async Task ActivityLogStore_ScrubsSecretsFiltersByAccountAndEnforcesCap()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AppDataPaths paths = new(_tempRoot);
        ActivityLogStore store = new(paths);

        await store.AppendAsync("MCP", "search_emails", "Búsqueda con token=abc123456789", "acc-1", "Trabajo", cancellationToken: ct);
        await store.AppendAsync("MCP", "get_mailbox_stats", "Recuento contrastado en buzón", "acc-2", "Personal", cancellationToken: ct);

        IReadOnlyList<ActivityLogEntry> all = await store.GetRecentAsync(limit: 10, cancellationToken: ct);
        Assert.Equal(2, all.Count);
        Assert.Equal("get_mailbox_stats", all[0].Action);
        Assert.DoesNotContain("abc123456789", all[1].Summary, StringComparison.Ordinal);
        Assert.Contains(LogScrubber.RedactedPlaceholder, all[1].Summary, StringComparison.Ordinal);

        IReadOnlyList<ActivityLogEntry> filtered = await store.GetRecentAsync(accountId: "acc-1", cancellationToken: ct);
        Assert.Single(filtered);
        Assert.Equal("acc-1", filtered[0].AccountId);

        await store.ClearAsync(ct);
        Assert.Empty(await store.GetRecentAsync(cancellationToken: ct));
    }

    [Fact]
    public void AppPreferencesStore_DefaultsToMinimizeToTrayAndAutoLanguageAndPersistsAtomically()
    {
        AppDataPaths paths = new(_tempRoot);
        AppPreferencesStore store = new(paths);

        AppPreferences defaults = store.Load();
        Assert.True(defaults.MinimizeToTrayOnClose);
        Assert.Equal(AppLanguagePreference.Auto, defaults.Language);

        store.Save(new AppPreferences(MinimizeToTrayOnClose: false, Language: AppLanguagePreference.Spanish));
        AppPreferences savedSpanish = store.Load();
        Assert.False(savedSpanish.MinimizeToTrayOnClose);
        Assert.Equal(AppLanguagePreference.Spanish, savedSpanish.Language);

        store.Save(new AppPreferences(MinimizeToTrayOnClose: true, Language: AppLanguagePreference.English));
        AppPreferences savedEnglish = store.Load();
        Assert.True(savedEnglish.MinimizeToTrayOnClose);
        Assert.Equal(AppLanguagePreference.English, savedEnglish.Language);
    }
}
