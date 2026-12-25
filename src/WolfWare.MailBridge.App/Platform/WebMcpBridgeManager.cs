using System.Diagnostics;
using System.Globalization;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.Platform;

public sealed class WebMcpBridgeManager : IDisposable
{
    private readonly AppPreferencesStore _preferencesStore;
    private readonly WebMcpTokenStore _tokenStore;
    private readonly HttpClient _healthClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly Lock _syncLock = new();

    private Process? _serverProcess;
    private int _runningPort;
    private bool _disposed;

    public WebMcpBridgeManager(AppPreferencesStore preferencesStore, WebMcpTokenStore tokenStore)
    {
        _preferencesStore = preferencesStore ?? throw new ArgumentNullException(nameof(preferencesStore));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
    }

    public event EventHandler? StateChanged;

    public bool IsRunning
    {
        get
        {
            lock (_syncLock)
            {
                return _serverProcess is { HasExited: false };
            }
        }
    }

    public int ActivePort
    {
        get
        {
            lock (_syncLock)
            {
                return _runningPort > 0 ? _runningPort : _preferencesStore.Load().EffectiveWebMcpPort;
            }
        }
    }

    public string EndpointUrl => WebMcpCommandBuilder.BuildLocalEndpointUrl(ActivePort);

    public string GetOrCreateBearerToken() => _tokenStore.GetOrCreateToken();

    public string RotateBearerToken() => _tokenStore.RotateToken();

    public async Task<(bool Succeeded, string Message)> StartAsync(int port, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int normalizedPort = AppPreferencesStore.NormalizeWebMcpPort(port);
        string? serverExe = ResolveBundledMcpServerExe();
        if (string.IsNullOrWhiteSpace(serverExe))
        {
            return (false, AppLocalization.Get("WebMcp_ServerExeMissing"));
        }

        StopInternal();
        _ = _tokenStore.GetOrCreateToken();

        ProcessStartInfo psi = new()
        {
            FileName = serverExe,
            Arguments = string.Create(CultureInfo.InvariantCulture, $"--http --port {normalizedPort}"),
            WorkingDirectory = Path.GetDirectoryName(serverExe) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = false,
            RedirectStandardError = true,
        };

        Process? started = Process.Start(psi);
        if (started is null)
        {
            return (false, AppLocalization.Get("WebMcp_StartFailed"));
        }

        // Drenar stderr en segundo plano para evitar bloqueo de búfer del proceso hijo
        _ = DrainStandardErrorAsync(started);

        lock (_syncLock)
        {
            _serverProcess = started;
            _runningPort = normalizedPort;
        }

        bool healthy = await WaitForHealthAsync(normalizedPort, started, cancellationToken).ConfigureAwait(false);
        if (!healthy)
        {
            StopInternal();
            NotifyStateChanged();
            return (false, AppLocalization.Format("WebMcp_HealthFailed", normalizedPort));
        }

        NotifyStateChanged();
        return (true, AppLocalization.Format("WebMcp_StartedMsg", EndpointUrl));
    }

    public void Stop()
    {
        StopInternal();
        NotifyStateChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopInternal();
        _healthClient.Dispose();
    }

    private async Task<bool> WaitForHealthAsync(int port, Process process, CancellationToken cancellationToken)
    {
        Uri healthUri = new(WebMcpCommandBuilder.BuildHealthEndpointUrl(port));
        for (int attempt = 0; attempt < 20; attempt++)
        {
            if (process.HasExited)
            {
                return false;
            }

            try
            {
                using HttpResponseMessage response = await _healthClient.GetAsync(healthUri, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                Debug.WriteLine($"[WebMcp] Waiting for health endpoint: {ex.Message}");
            }

            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private static async Task DrainStandardErrorAsync(Process process)
    {
        try
        {
            while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is string line)
            {
                Debug.WriteLine($"[WebMcp] {LogScrubber.Scrub(line)}");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or ObjectDisposedException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private void StopInternal()
    {
        Process? toStop;
        lock (_syncLock)
        {
            toStop = _serverProcess;
            _serverProcess = null;
            _runningPort = 0;
        }

        if (toStop is null)
        {
            return;
        }

        try
        {
            if (!toStop.HasExited)
            {
                toStop.Kill(entireProcessTree: true);
                _ = toStop.WaitForExit(3_000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Debug.WriteLine(ex.Message);
        }
        finally
        {
            toStop.Dispose();
        }
    }

    private static string? ResolveBundledMcpServerExe()
    {
        string direct = Path.Combine(AppContext.BaseDirectory, "WolfWare.MailBridge.McpServer.exe");
        if (File.Exists(direct))
        {
            return direct;
        }

        string nested = Path.Combine(AppContext.BaseDirectory, "McpServer", "WolfWare.MailBridge.McpServer.exe");
        return File.Exists(nested) ? nested : null;
    }

    private void NotifyStateChanged()
    {
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
