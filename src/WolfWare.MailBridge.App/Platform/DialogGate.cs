using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WolfWare.MailBridge.App.Platform;

/// <summary>
/// Serializa la apertura de <see cref="ContentDialog"/> en WinUI 3 para evitar la excepción COM 0x80000019
/// ("Only a single ContentDialog can be open at any time") ante dobles clics o eventos concurrentes.
/// </summary>
public sealed class DialogGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private bool _disposed;

    public async Task<ContentDialogResult?> TryShowAsync(ContentDialog dialog, XamlRoot? xamlRoot)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        if (_disposed || xamlRoot is null)
        {
            return null;
        }

        if (!await _semaphore.WaitAsync(0))
        {
            return null;
        }

        try
        {
            dialog.XamlRoot = xamlRoot;
            return await dialog.ShowAsync();
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
            return null;
        }
        finally
        {
            if (!_disposed)
            {
                _semaphore.Release();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _semaphore.Dispose();
    }
}
