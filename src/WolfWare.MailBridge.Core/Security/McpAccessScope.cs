namespace WolfWare.MailBridge.Core.Security;

public sealed record McpCallerScope(
    string CallerLabel,
    IReadOnlySet<string>? AllowedAccountIds)
{
    public bool IsAccountAllowed(string accountId)
    {
        if (AllowedAccountIds is null)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(accountId) && AllowedAccountIds.Contains(accountId);
    }
}

public static class McpCallerScopeAmbient
{
    private static readonly AsyncLocal<McpCallerScope?> CurrentScope = new();
    private static McpCallerScope? _defaultProcessScope;

    public static McpCallerScope? Current => CurrentScope.Value ?? _defaultProcessScope;

    public static void SetDefaultProcessScope(McpCallerScope? scope)
    {
        _defaultProcessScope = scope;
    }

    public static IDisposable BeginScope(McpCallerScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        McpCallerScope? previous = CurrentScope.Value;
        CurrentScope.Value = scope;
        return new ScopeHandle(previous);
    }

    private sealed class ScopeHandle(McpCallerScope? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CurrentScope.Value = previous;
        }
    }
}
