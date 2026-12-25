using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

/// <remarks>
/// Almacén JSON + DPAPI por usuario diseñado para uso de escritorio (hasta ~50 cuentas por perfil).
/// </remarks>
public sealed partial class AccountStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly AppDataPaths _paths;
    private readonly AccountSecretRepository _secrets;
    private readonly TimeProvider _timeProvider;

    public AccountStore(
        AppDataPaths paths,
        ICredentialProtector protector,
        TimeProvider? timeProvider = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _secrets = new AccountSecretRepository(_paths, protector ?? throw new ArgumentNullException(nameof(protector)));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_-]{2,63}$", RegexOptions.NonBacktracking)]
    private static partial Regex AccountIdRegex();

    public static string GenerateAccountId(string emailAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emailAddress);
        StringBuilder sb = new(32);
        foreach (char ch in emailAddress.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(ch);
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }

            if (sb.Length >= 24)
            {
                break;
            }
        }

        string prefix = sb.ToString().Trim('-');
        if (prefix.Length < 3)
        {
            prefix = "account";
        }

        return $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    public Task<IReadOnlyList<MailAccount>> GetAllAsync(CancellationToken cancellationToken = default) =>
        ExecuteLockedAsync<IReadOnlyList<MailAccount>>(() => ReadDocument().Accounts, cancellationToken);

    public Task<MailAccount?> GetByIdAsync(string accountId, CancellationToken cancellationToken = default)
    {
        ValidateAccountId(accountId);
        return ExecuteLockedAsync(
            () => ReadDocument().Accounts.FirstOrDefault(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase)),
            cancellationToken);
    }

    public Task<MailAccount?> ResolveAccountAsync(string? accountSelector, CancellationToken cancellationToken = default) =>
        ResolveAccountAsync(accountSelector, allowedAccountIds: null, cancellationToken);

    public Task<MailAccount?> ResolveAccountAsync(
        string? accountSelector,
        IReadOnlySet<string>? allowedAccountIds,
        CancellationToken cancellationToken = default) =>
        ExecuteLockedAsync(
            () =>
            {
                List<MailAccount> accounts = ReadDocument().Accounts;
                if (allowedAccountIds is not null)
                {
                    accounts = accounts.Where(a => allowedAccountIds.Contains(a.Id)).ToList();
                }

                if (accounts.Count == 0)
                {
                    return null;
                }

                if (string.IsNullOrWhiteSpace(accountSelector))
                {
                    return accounts.FirstOrDefault(a => a.IsDefault && a.IsEnabled)
                        ?? accounts.FirstOrDefault(a => a.IsDefault)
                        ?? accounts.FirstOrDefault(a => a.IsEnabled)
                        ?? accounts[0];
                }

                string trimmed = accountSelector.Trim();
                return accounts.FirstOrDefault(a =>
                    string.Equals(a.Id, trimmed, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.EmailAddress, trimmed, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.DisplayName, trimmed, StringComparison.OrdinalIgnoreCase));
            },
            cancellationToken);

    public Task<MailAccount> SaveAsync(
        MailAccount account,
        string? newPassword = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        ValidateAccountForSave(account);

        return ExecuteLockedAsync(
            () =>
            {
                _paths.EnsureDirectories();
                AccountStoreDocument doc = ReadDocument();
                DateTimeOffset now = _timeProvider.GetUtcNow();

                int existingIndex = doc.Accounts.FindIndex(a => string.Equals(a.Id, account.Id, StringComparison.OrdinalIgnoreCase));
                MailAccount? existing = existingIndex >= 0 ? doc.Accounts[existingIndex] : null;
                bool shouldBeDefault = account.IsDefault || doc.Accounts.Count == 0 || (existing is not null && existing.IsDefault && doc.Accounts.Count == 1);

                if (shouldBeDefault)
                {
                    for (int i = 0; i < doc.Accounts.Count; i++)
                    {
                        if (doc.Accounts[i].IsDefault)
                        {
                            doc.Accounts[i] = doc.Accounts[i] with { IsDefault = false };
                        }
                    }
                }

                MailAccount normalized = account with
                {
                    Id = existing?.Id ?? account.Id,
                    EmailAddress = account.EmailAddress.Trim(),
                    Domain = account.Domain.Trim().ToLowerInvariant(),
                    Username = account.Username.Trim(),
                    DisplayName = account.DisplayName.Trim(),
                    WebmailUrl = NormalizeWebmailUrl(account.WebmailUrl),
                    IsDefault = shouldBeDefault,
                    Permissions = account.EffectivePermissions,
                    CreatedAtUtc = existing?.CreatedAtUtc ?? (account.CreatedAtUtc == default ? now : account.CreatedAtUtc),
                    UpdatedAtUtc = now,
                    LastCheckedAtUtc = account.LastCheckedAtUtc ?? existing?.LastCheckedAtUtc,
                    LastKnownTotalMessages = account.LastKnownTotalMessages ?? existing?.LastKnownTotalMessages,
                    LastKnownUnreadMessages = account.LastKnownUnreadMessages ?? existing?.LastKnownUnreadMessages,
                };

                bool createdNewSecret = false;
                if (!string.IsNullOrEmpty(newPassword))
                {
                    _secrets.SaveSecret(normalized.Id, newPassword);
                    createdNewSecret = existing is null;
                }
                else if (existing is null)
                {
                    throw new ArgumentException(AppLocalization.Get("Store_PasswordRequired"), nameof(newPassword));
                }

                int savedIndex;
                if (existingIndex >= 0)
                {
                    doc.Accounts[existingIndex] = normalized;
                    savedIndex = existingIndex;
                }
                else
                {
                    doc.Accounts.Add(normalized);
                    savedIndex = doc.Accounts.Count - 1;
                }

                EnsureSingleDefault(doc.Accounts);
                try
                {
                    WriteDocumentAtomically(doc);
                }
                catch
                {
                    if (createdNewSecret)
                    {
                        _secrets.DeleteSecret(normalized.Id);
                    }

                    throw;
                }

                return doc.Accounts[savedIndex];
            },
            cancellationToken);
    }

    public Task<string?> GetPasswordAsync(string accountId, CancellationToken cancellationToken = default)
    {
        ValidateAccountId(accountId);
        return ExecuteLockedAsync(() => _secrets.ReadSecret(accountId), cancellationToken);
    }

    public Task<bool> SetDefaultAsync(string accountId, CancellationToken cancellationToken = default)
    {
        ValidateAccountId(accountId);
        return ExecuteLockedAsync(
            () =>
            {
                AccountStoreDocument doc = ReadDocument();
                int index = doc.Accounts.FindIndex(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    return false;
                }

                DateTimeOffset now = _timeProvider.GetUtcNow();
                for (int i = 0; i < doc.Accounts.Count; i++)
                {
                    bool isTarget = i == index;
                    doc.Accounts[i] = doc.Accounts[i] with { IsDefault = isTarget, UpdatedAtUtc = isTarget ? now : doc.Accounts[i].UpdatedAtUtc };
                }

                WriteDocumentAtomically(doc);
                return true;
            },
            cancellationToken);
    }

    public Task<bool> SetEnabledAsync(string accountId, bool isEnabled, CancellationToken cancellationToken = default) =>
        UpdateAccountAsync(accountId, a => a with { IsEnabled = isEnabled, UpdatedAtUtc = _timeProvider.GetUtcNow() }, cancellationToken);

    public Task<bool> UpdatePermissionsAsync(string accountId, AccountPermissions permissions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return UpdateAccountAsync(accountId, a => a with { Permissions = permissions, UpdatedAtUtc = _timeProvider.GetUtcNow() }, cancellationToken);
    }

    public Task UpdateLastMailboxCountAsync(
        string accountId,
        int totalMessages,
        int unreadMessages,
        DateTimeOffset checkedAtUtc,
        CancellationToken cancellationToken = default) =>
        UpdateAccountAsync(
            accountId,
            a => a with { LastCheckedAtUtc = checkedAtUtc, LastKnownTotalMessages = totalMessages, LastKnownUnreadMessages = unreadMessages },
            cancellationToken);

    public Task<bool> DeleteAsync(string accountId, CancellationToken cancellationToken = default)
    {
        ValidateAccountId(accountId);
        return ExecuteLockedAsync(
            () =>
            {
                AccountStoreDocument doc = ReadDocument();
                int removed = doc.Accounts.RemoveAll(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase));
                if (removed == 0)
                {
                    return false;
                }

                EnsureSingleDefault(doc.Accounts);
                WriteDocumentAtomically(doc);
                _secrets.DeleteSecret(accountId);
                return true;
            },
            cancellationToken);
    }

    private Task<bool> UpdateAccountAsync(string accountId, Func<MailAccount, MailAccount> mutator, CancellationToken cancellationToken)
    {
        ValidateAccountId(accountId);
        return ExecuteLockedAsync(
            () =>
            {
                AccountStoreDocument doc = ReadDocument();
                int index = doc.Accounts.FindIndex(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    return false;
                }

                doc.Accounts[index] = mutator(doc.Accounts[index]);
                WriteDocumentAtomically(doc);
                return true;
            },
            cancellationToken);
    }

    private static void ValidateAccountForSave(MailAccount account)
    {
        ValidateAccountId(account.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(account.EmailAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(account.Domain);
        ArgumentException.ThrowIfNullOrWhiteSpace(account.Username);
        ArgumentNullException.ThrowIfNull(account.Imap);
        ArgumentNullException.ThrowIfNull(account.Smtp);
        ArgumentException.ThrowIfNullOrWhiteSpace(account.Imap.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(account.Smtp.Host);

        if (account.Imap.Port is < 1 or > 65535 || account.Smtp.Port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(account), AppLocalization.Get("Store_InvalidPorts"));
        }
    }

    private static string? NormalizeWebmailUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        WebmailUrlValidationResult validation = WebmailUrlValidator.Validate(rawUrl, allowPrivateHosts: true);
        if (!validation.IsValid || validation.NormalizedUri is null)
        {
            throw new ArgumentException(validation.ErrorMessage, nameof(rawUrl));
        }

        return validation.NormalizedUri.AbsoluteUri;
    }

    private static void ValidateAccountId(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || !AccountIdRegex().IsMatch(accountId))
        {
            throw new ArgumentException(AppLocalization.Get("Store_InvalidAccountId"), nameof(accountId));
        }
    }

    private static void EnsureSingleDefault(List<MailAccount> accounts)
    {
        if (accounts.Count == 0)
        {
            return;
        }

        int defaultIndex = accounts.FindIndex(a => a.IsDefault);
        if (defaultIndex < 0)
        {
            accounts[0] = accounts[0] with { IsDefault = true };
            return;
        }

        for (int i = 0; i < accounts.Count; i++)
        {
            bool shouldBeDefault = i == defaultIndex;
            if (accounts[i].IsDefault != shouldBeDefault)
            {
                accounts[i] = accounts[i] with { IsDefault = shouldBeDefault };
            }
        }
    }

    private AccountStoreDocument ReadDocument()
    {
        if (!File.Exists(_paths.AccountsFilePath))
        {
            return new AccountStoreDocument();
        }

        string json = AtomicFileStorage.ReadAllTextShared(_paths.AccountsFilePath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AccountStoreDocument();
        }

        try
        {
            return JsonSerializer.Deserialize<AccountStoreDocument>(json, JsonOptions) ?? new AccountStoreDocument();
        }
        catch (JsonException ex)
        {
            // Backup idempotente por hash SHA-256 corto (evita spam de .corrupt.*.bak ante reintentos MCP/UI)
            string shortHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)).AsSpan(0, 4));
            string corruptBackup = $"{_paths.AccountsFilePath}.corrupt.{shortHash}.bak";
            if (!File.Exists(corruptBackup))
            {
                AtomicFileStorage.CopyFileWithAcl(_paths.AccountsFilePath, corruptBackup);
            }

            throw new InvalidOperationException(
                AppLocalization.Format("Store_CorruptAccountsFile", Path.GetFileName(corruptBackup)),
                ex);
        }
    }

    private void WriteDocumentAtomically(AccountStoreDocument doc)
    {
        _paths.EnsureDirectories();
        AtomicFileStorage.WriteTextAtomically(_paths.AccountsFilePath, JsonSerializer.Serialize(doc, JsonOptions), restrictAcl: true);
    }

    private Task<T> ExecuteLockedAsync<T>(Func<T> func, CancellationToken cancellationToken) =>
        NamedMutexGuard.ExecuteAsync(_paths.StoreMutexName, "Store_MutexTimeout", func, cancellationToken);

    private sealed class AccountStoreDocument
    {
        public int SchemaVersion { get; set; } = 1;
        public List<MailAccount> Accounts { get; set; } = [];
    }
}
