namespace WolfWare.MailBridge.App.ViewModels;

/// <summary>
/// Coordina la cancelación cooperativa y la versión lógica de cargas asincrónicas de la bandeja en RAM,
/// descartando respuestas rezagadas tras cambios rápidos de cuenta o carpeta.
/// </summary>
internal sealed class MailboxLoadCoordinator : IDisposable
{
    private CancellationTokenSource? _activeCts;
    private long _version;
    private bool _disposed;

    public (long Version, CancellationToken Token) BeginScope()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        CancellationTokenSource next = new();
        _activeCts = next;
        return (Interlocked.Increment(ref _version), next.Token);
    }

    public void InvalidateAndCancel()
    {
        Interlocked.Increment(ref _version);
        CancelPending();
    }

    public bool IsCurrent(long version) => version == Volatile.Read(ref _version);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelPending();
    }

    private void CancelPending()
    {
        CancellationTokenSource? previous = Interlocked.Exchange(ref _activeCts, null);
        if (previous is null)
        {
            return;
        }

        try
        {
            previous.Cancel();
        }
        finally
        {
            previous.Dispose();
        }
    }
}
