using System.Text;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Security;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed class AccountStoreAndPermissionsTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"wwmb-acc-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AccountStore_NeverWritesPlaintextPasswordAndManagesLifecycle()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AppDataPaths paths = new(_tempRoot);
        ICredentialProtector protector = OperatingSystem.IsWindows()
            ? new DpapiCredentialProtector()
            : new TestCredentialProtector();

        AccountStore store = new(paths, protector);

        const string secret1 = "ContrasenaMuySecreta#1";
        const string secret2 = "ContrasenaMuySecreta#2";

        MailAccount first = CreateAccount("cuenta-principal", "Trabajo", "equipo@example.org", isDefault: false);
        MailAccount second = CreateAccount("cuenta-soporte", "Soporte", "soporte@example.net", isDefault: false);

        MailAccount savedFirst = await store.SaveAsync(first, secret1, ct);
        Assert.True(savedFirst.IsDefault);
        await store.SaveAsync(second, secret2, ct);

        // El archivo accounts.json jamás puede contener las contraseñas en claro
        string accountsJson = await File.ReadAllTextAsync(paths.AccountsFilePath, Encoding.UTF8, ct);
        Assert.DoesNotContain(secret1, accountsJson, StringComparison.Ordinal);
        Assert.DoesNotContain(secret2, accountsJson, StringComparison.Ordinal);

        Assert.Equal(secret1, await store.GetPasswordAsync("cuenta-principal", ct));
        Assert.Equal(secret2, await store.GetPasswordAsync("cuenta-soporte", ct));

        // Resolución por defecto, por email y por nombre visible
        MailAccount? resolvedDefault = await store.ResolveAccountAsync(null, ct);
        Assert.Equal("cuenta-principal", resolvedDefault?.Id);

        MailAccount? resolvedByEmail = await store.ResolveAccountAsync("soporte@example.net", ct);
        Assert.Equal("cuenta-soporte", resolvedByEmail?.Id);

        // Cambiar cuenta predeterminada y pausar la primera
        Assert.True(await store.SetDefaultAsync("cuenta-soporte", ct));
        Assert.True(await store.SetEnabledAsync("cuenta-principal", false, ct));

        MailAccount? newDefault = await store.ResolveAccountAsync(null, ct);
        Assert.Equal("cuenta-soporte", newDefault?.Id);

        // Actualizar recuento contrastable y permisos
        DateTimeOffset checkedAt = DateTimeOffset.UtcNow;
        await store.UpdateLastMailboxCountAsync("cuenta-soporte", 142, 7, checkedAt, ct);
        Assert.True(await store.UpdatePermissionsAsync(
            "cuenta-soporte",
            new AccountPermissions(AccountPermissionLevel.ReadAndDrafts, RequireConfirmationBeforeSendOrDelete: true),
            ct));

        MailAccount? loaded = await store.GetByIdAsync("cuenta-soporte", ct);
        Assert.NotNull(loaded);
        Assert.Equal(142, loaded.LastKnownTotalMessages);
        Assert.Equal(7, loaded.LastKnownUnreadMessages);
        Assert.Equal(AccountPermissionLevel.ReadAndDrafts, loaded.EffectivePermissions.Level);

        // Actualizar metadatos preserva el recuento conocido y la contraseña en lookup insensible a mayúsculas
        MailAccount edited = loaded with
        {
            DisplayName = "Soporte Actualizado",
            LastCheckedAtUtc = null,
            LastKnownTotalMessages = null,
            LastKnownUnreadMessages = null,
        };
        await store.SaveAsync(edited, newPassword: null, ct);

        MailAccount? reloaded = await store.GetByIdAsync("CUENTA-SOPORTE", ct);
        Assert.NotNull(reloaded);
        Assert.Equal("cuenta-soporte", reloaded.Id);
        Assert.Equal("Soporte Actualizado", reloaded.DisplayName);
        Assert.Equal(142, reloaded.LastKnownTotalMessages);
        Assert.Equal(7, reloaded.LastKnownUnreadMessages);
        Assert.Equal(secret2, await store.GetPasswordAsync("CUENTA-SOPORTE", ct));

        // Borrar cuenta elimina metadatos y blob secreto .dpapi; borrar cuenta inexistente devuelve false
        Assert.False(await store.DeleteAsync("cuenta-inexistente", ct));
        Assert.True(await store.DeleteAsync("cuenta-principal", ct));
        Assert.Null(await store.GetPasswordAsync("cuenta-principal", ct));
        Assert.False(File.Exists(Path.Combine(paths.SecretsDirectory, "cuenta-principal.dpapi")));
    }

    [Fact]
    public async Task AccountStore_RejectsPathTraversalAccountIdAndUnsafeWebmail()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AppDataPaths paths = new(_tempRoot);
        AccountStore store = new(paths, new TestCredentialProtector());

        MailAccount badId = CreateAccount("../escape", "Mala", "a@example.org", isDefault: true);
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(badId, "Secreto123", ct));

        MailAccount badWebmail = CreateAccount("cuenta-valida", "Webmail", "a@example.org", isDefault: true) with
        {
            WebmailUrl = "javascript:alert(1)",
        };
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(badWebmail, "Secreto123", ct));
    }

    [Fact]
    public async Task AccountStore_FailsClosedWithBackupOnCorruptedAccountsFile()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AppDataPaths paths = new(_tempRoot);
        paths.EnsureDirectories();
        await File.WriteAllTextAsync(paths.AccountsFilePath, "{ broken json !!!", Encoding.UTF8, ct);

        AccountStore store = new(paths, new TestCredentialProtector());
        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => store.GetAllAsync(ct));
        Assert.Contains(".corrupt.", ex.Message, StringComparison.Ordinal);
        // Lecturas repetidas del mismo JSON corrupto NO deben generar copias .bak duplicadas
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.GetAllAsync(ct));
        Assert.Single(Directory.GetFiles(paths.RootDirectory, "accounts.json.corrupt.*.bak"));
    }

    [Fact]
    public void PermissionGuard_EnforcesAllThreeLevelsPauseAndConfirmationSwitch()
    {
        MailAccount paused = CreateAccount("acc-paused", "Pausada", "a@example.org", true) with { IsEnabled = false };
        Assert.Equal(PermissionOutcome.Denied, PermissionGuard.Evaluate(paused, MailOperationKind.Read).Outcome);

        MailAccount readOnly = CreateAccount("acc-ro", "Solo lectura", "a@example.org", true) with
        {
            Permissions = new AccountPermissions(AccountPermissionLevel.ReadOnly, true),
        };
        Assert.True(PermissionGuard.Evaluate(readOnly, MailOperationKind.Read).IsAllowed);
        Assert.Equal(PermissionOutcome.Denied, PermissionGuard.Evaluate(readOnly, MailOperationKind.Draft).Outcome);
        Assert.Equal(PermissionOutcome.Denied, PermissionGuard.Evaluate(readOnly, MailOperationKind.DeleteDraft).Outcome);
        Assert.Equal(PermissionOutcome.Denied, PermissionGuard.Evaluate(readOnly, MailOperationKind.Send).Outcome);

        MailAccount readAndDrafts = CreateAccount("acc-rd", "Borradores", "a@example.org", true) with
        {
            Permissions = new AccountPermissions(AccountPermissionLevel.ReadAndDrafts, RequireConfirmationBeforeSendOrDelete: true),
        };
        Assert.True(PermissionGuard.Evaluate(readAndDrafts, MailOperationKind.Draft).IsAllowed);
        Assert.Equal(PermissionOutcome.RequiresConfirmation, PermissionGuard.Evaluate(readAndDrafts, MailOperationKind.DeleteDraft, userConfirmed: false).Outcome);
        Assert.True(PermissionGuard.Evaluate(readAndDrafts, MailOperationKind.DeleteDraft, userConfirmed: true).IsAllowed);
        Assert.Equal(PermissionOutcome.CreateDraftInsteadOfSend, PermissionGuard.Evaluate(readAndDrafts, MailOperationKind.Send).Outcome);
        Assert.Equal(PermissionOutcome.Denied, PermissionGuard.Evaluate(readAndDrafts, MailOperationKind.Organize).Outcome);

        MailAccount fullSafe = CreateAccount("acc-full", "Completa", "a@example.org", true) with
        {
            Permissions = new AccountPermissions(AccountPermissionLevel.FullAccess, RequireConfirmationBeforeSendOrDelete: true),
        };
        Assert.True(PermissionGuard.Evaluate(fullSafe, MailOperationKind.Organize).IsAllowed);
        Assert.Equal(PermissionOutcome.RequiresConfirmation, PermissionGuard.Evaluate(fullSafe, MailOperationKind.DeleteDraft, userConfirmed: false).Outcome);
        Assert.True(PermissionGuard.Evaluate(fullSafe, MailOperationKind.DeleteDraft, userConfirmed: true).IsAllowed);
        Assert.Equal(PermissionOutcome.CreateDraftInsteadOfSend, PermissionGuard.Evaluate(fullSafe, MailOperationKind.Send, userConfirmed: false).Outcome);
        Assert.True(PermissionGuard.Evaluate(fullSafe, MailOperationKind.Send, userConfirmed: true).IsAllowed);
        Assert.Equal(PermissionOutcome.RequiresConfirmation, PermissionGuard.Evaluate(fullSafe, MailOperationKind.DeletePermanently, userConfirmed: false).Outcome);
        Assert.True(PermissionGuard.Evaluate(fullSafe, MailOperationKind.DeletePermanently, userConfirmed: true).IsAllowed);

        MailAccount autonomous = CreateAccount("acc-auto", "Autónoma", "a@example.org", true) with
        {
            Permissions = AccountPermissions.FullAutonomousPreset,
        };
        Assert.True(autonomous.EffectivePermissions.IsFullAutonomousMode);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.Read, userConfirmed: false).IsAllowed);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.Draft, userConfirmed: false).IsAllowed);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.DeleteDraft, userConfirmed: false).IsAllowed);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.Organize, userConfirmed: false).IsAllowed);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.Send, userConfirmed: false).IsAllowed);
        Assert.True(PermissionGuard.Evaluate(autonomous, MailOperationKind.DeletePermanently, userConfirmed: false).IsAllowed);
    }

    private static MailAccount CreateAccount(string id, string displayName, string email, bool isDefault)
    {
        string domain = email[(email.IndexOf('@', StringComparison.Ordinal) + 1)..];
        return new MailAccount(
            Id: id,
            DisplayName: displayName,
            EmailAddress: email,
            Domain: domain,
            Username: email,
            Imap: new ServerEndpoint($"imap.{domain}", 993, MailSecurityMode.SslTls),
            Smtp: new ServerEndpoint($"smtp.{domain}", 465, MailSecurityMode.SslTls),
            WebmailUrl: $"https://webmail.{domain}/",
            IsDefault: isDefault,
            IsEnabled: true);
    }

    private sealed class TestCredentialProtector : ICredentialProtector
    {
        public byte[] Protect(string secret, string purposeKey) =>
            Encoding.UTF8.GetBytes($"ENC[{purposeKey.Trim().ToLowerInvariant()}]:{Convert.ToBase64String(Encoding.UTF8.GetBytes(secret))}");

        public string Unprotect(byte[] protectedBytes, string purposeKey)
        {
            string raw = Encoding.UTF8.GetString(protectedBytes);
            string prefix = $"ENC[{purposeKey.Trim().ToLowerInvariant()}]:";
            if (!raw.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Entropía no coincide.");
            }

            return Encoding.UTF8.GetString(Convert.FromBase64String(raw[prefix.Length..]));
        }
    }
}
