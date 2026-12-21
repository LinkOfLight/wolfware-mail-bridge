using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

internal static class NamedMutexGuard
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static Task<T> ExecuteAsync<T>(
        string mutexName,
        string timeoutResourceKey,
        Func<T> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeoutResourceKey);
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run(
            () => Execute(mutexName, AppLocalization.Get(timeoutResourceKey), action, cancellationToken),
            cancellationToken);
    }

    public static Task ExecuteAsync(
        string mutexName,
        string timeoutResourceKey,
        Action action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return ExecuteAsync(
            mutexName,
            timeoutResourceKey,
            () =>
            {
                action();
                return true;
            },
            cancellationToken);
    }

    public static T Execute<T>(
        string mutexName,
        string timeoutMessage,
        Func<T> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        using Mutex mutex = new(initiallyOwned: false, mutexName);
        bool acquired = false;
        try
        {
            try
            {
                acquired = WaitWithCancellation(mutex, cancellationToken);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                throw new TimeoutException(timeoutMessage);
            }

            return action();
        }
        finally
        {
            if (acquired)
            {
                mutex.ReleaseMutex();
            }
        }
    }

    private static bool WaitWithCancellation(Mutex mutex, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            return mutex.WaitOne(DefaultTimeout);
        }

        int signaled = WaitHandle.WaitAny([mutex, cancellationToken.WaitHandle], DefaultTimeout);
        if (signaled == 1)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return signaled == 0;
    }
}
