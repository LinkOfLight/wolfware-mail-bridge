using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using WolfWare.MailBridge.Core.Localization;
using static WolfWare.MailBridge.App.Platform.TrayNativeMethods;

namespace WolfWare.MailBridge.App.Platform;

// Puente Win32 Shell_NotifyIconW para el área de notificación (WindowsAppSDK 2.7.2 no incluye un control NotifyIcon nativo).
internal sealed class TrayIconController : IDisposable
{
    private const uint CmdOpen = 1001;
    private const uint CmdRefresh = 1002;
    private const uint CmdToggleAiPause = 1004;
    private const uint CmdExit = 1003;
    private const int MaxStartupRetries = 6;

    private static readonly ConcurrentDictionary<nint, TrayIconController> ActiveControllers = new();
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");

    private readonly string _windowClassName = $"WolfWareMailBridgeTray_{Guid.NewGuid():N}";
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Action _onOpenRequested;
    private readonly Action _onRefreshRequested;
    private readonly Func<bool> _isAiPausedProvider;
    private readonly Action _onToggleAiPauseRequested;
    private readonly Action _onExitRequested;

    private DispatcherQueueTimer? _retryTimer;
    private int _retryAttempts;
    private nint _messageHwnd;
    private nint _hIcon;
    private bool _ownsIconHandle;
    private string _currentTooltip = string.Empty;
    private bool _iconAdded;
    private bool _isVersion4;
    private bool _isMenuOpen;
    private bool _disposed;

    public TrayIconController(
        DispatcherQueue dispatcherQueue,
        string iconPath,
        string tooltip,
        Action onOpenRequested,
        Action onRefreshRequested,
        Func<bool> isAiPausedProvider,
        Action onToggleAiPauseRequested,
        Action onExitRequested)
    {
        ArgumentNullException.ThrowIfNull(dispatcherQueue);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(tooltip);
        _dispatcherQueue = dispatcherQueue;
        _onOpenRequested = onOpenRequested ?? throw new ArgumentNullException(nameof(onOpenRequested));
        _onRefreshRequested = onRefreshRequested ?? throw new ArgumentNullException(nameof(onRefreshRequested));
        _isAiPausedProvider = isAiPausedProvider ?? throw new ArgumentNullException(nameof(isAiPausedProvider));
        _onToggleAiPauseRequested = onToggleAiPauseRequested ?? throw new ArgumentNullException(nameof(onToggleAiPauseRequested));
        _onExitRequested = onExitRequested ?? throw new ArgumentNullException(nameof(onExitRequested));
        _currentTooltip = tooltip;

        Initialize(iconPath, tooltip);
    }

    public unsafe void UpdateTooltip(string tooltip)
    {
        if (_disposed || !_iconAdded || _messageHwnd == nint.Zero || string.IsNullOrWhiteSpace(tooltip))
        {
            return;
        }

        _currentTooltip = tooltip;
        NotifyIconDataW data = CreateNotifyIconData();
        data.uFlags = _isVersion4 ? (NifTip | NifShowTip) : NifTip;
        WriteFixedString(data.szTip, 128, tooltip);
        _ = ShellNotifyIconW(NimModify, in data);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopRetryTimer();

        if (_iconAdded && _messageHwnd != nint.Zero)
        {
            NotifyIconDataW data = CreateNotifyIconData();
            _ = ShellNotifyIconW(NimDelete, in data);
            _iconAdded = false;
        }

        if (_messageHwnd != nint.Zero)
        {
            ActiveControllers.TryRemove(_messageHwnd, out _);
            _ = DestroyWindow(_messageHwnd);
            _messageHwnd = nint.Zero;
        }

        if (_hIcon != nint.Zero)
        {
            if (_ownsIconHandle)
            {
                _ = DestroyIcon(_hIcon);
            }

            _hIcon = nint.Zero;
            _ownsIconHandle = false;
        }

        nint hInstance = GetModuleHandleW(null);
        _ = UnregisterClassW(_windowClassName, hInstance);
    }

    private unsafe void Initialize(string iconPath, string tooltip)
    {
        nint hInstance = GetModuleHandleW(null);

        fixed (char* classNamePtr = _windowClassName)
        {
            WndClassExW wndClass = new()
            {
                cbSize = (uint)sizeof(WndClassExW),
                lpfnWndProc = &StaticWndProc,
                hInstance = hInstance,
                lpszClassName = classNamePtr,
            };

            if (RegisterClassExW(in wndClass) == 0)
            {
                return;
            }
        }

        // Ventana oculta de nivel superior (WS_EX_TOOLWINDOW) para recibir TaskbarCreated si explorer.exe se reinicia
        _messageHwnd = CreateWindowExW(
            WsExToolWindow, _windowClassName, string.Empty, 0,
            0, 0, 0, 0, nint.Zero, nint.Zero, hInstance, nint.Zero);

        if (_messageHwnd == nint.Zero)
        {
            return;
        }

        ActiveControllers[_messageHwnd] = this;
        LoadBestTrayIcon(iconPath);

        RegisterTrayIcon(tooltip);
        if (!_iconAdded)
        {
            ScheduleStartupRetry();
        }
    }

    private unsafe void LoadBestTrayIcon(string iconPath)
    {
        int iconSize = ResolveTrayIconPixels();

        // 1. Carga nativa Win32 (user32 LoadImageW sobre AppIcon.ico con frames DIB BMP 32-bit a escala DPI; sin LR_DEFAULTSIZE)
        if (File.Exists(iconPath))
        {
            nint fileIcon = LoadImageW(nint.Zero, iconPath, ImageIcon, iconSize, iconSize, LrLoadFromFile);
            if (fileIcon != nint.Zero)
            {
                _hIcon = fileIcon;
                _ownsIconHandle = true;
                return;
            }
        }

        // 2. Fallback desde el recurso <ApplicationIcon> incrustado en el ejecutable actual
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) && File.Exists(processPath))
        {
            nint extractedSmall = nint.Zero;
            if (ExtractIconExW(processPath, 0, null, &extractedSmall, 1) > 0 && extractedSmall != nint.Zero)
            {
                _hIcon = extractedSmall;
                _ownsIconHandle = true;
                return;
            }
        }

        // 3. Garantía final: jamás registrar un icono de bandeja sin HICON válido
        _hIcon = LoadIconW(nint.Zero, IdiApplication);
        _ownsIconHandle = false;
    }

    private static int ResolveTrayIconPixels()
    {
        uint dpi = GetDpiForSystem();
        if (dpi >= 96)
        {
            int scaled = (int)Math.Round(16.0 * dpi / 96.0);
            if (scaled >= 16)
            {
                return scaled;
            }
        }

        int metricCx = GetSystemMetrics(SmCxSmIcon);
        int metricCy = GetSystemMetrics(SmCySmIcon);
        return Math.Max(16, Math.Max(metricCx, metricCy));
    }

    private unsafe void RegisterTrayIcon(string tooltip)
    {
        if (_messageHwnd == nint.Zero)
        {
            return;
        }

        // Secuencia oficial Win32:
        // 1) NIM_ADD con NIF_MESSAGE | NIF_ICON | NIF_TIP (sin NIF_SHOWTIP antes de fijar versión 4)
        NotifyIconDataW data = CreateNotifyIconData();
        data.uFlags = NifMessage | NifTip | (_hIcon != nint.Zero ? NifIcon : 0);
        data.uCallbackMessage = WmTrayCallback;
        data.hIcon = _hIcon;
        WriteFixedString(data.szTip, 128, tooltip);

        _iconAdded = ShellNotifyIconW(NimAdd, in data);
        if (!_iconAdded)
        {
            // Si ya existía una entrada tras reinicio de explorer.exe, intentar NIM_MODIFY
            _iconAdded = ShellNotifyIconW(NimModify, in data);
        }

        if (_iconAdded)
        {
            StopRetryTimer();

            // 2) Fijar versión 4 para posicionamiento correcto del menú contextual en Windows 11
            NotifyIconDataW versionData = CreateNotifyIconData();
            versionData.uTimeoutOrVersion = NotifyIconVersion4;
            _isVersion4 = ShellNotifyIconW(NimSetVersion, in versionData);

            // 3) Activar NIF_SHOWTIP ya en versión 4 para mostrar el tooltip estándar al pasar el ratón
            if (_isVersion4)
            {
                NotifyIconDataW tipData = CreateNotifyIconData();
                tipData.uFlags = NifTip | NifShowTip;
                WriteFixedString(tipData.szTip, 128, tooltip);
                _ = ShellNotifyIconW(NimModify, in tipData);
            }
        }
    }

    private void ScheduleStartupRetry()
    {
        if (_disposed || _retryTimer is not null)
        {
            return;
        }

        _retryAttempts = 0;
        DispatcherQueueTimer timer = _dispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.IsRepeating = true;
        timer.Tick += OnStartupRetryTick;
        _retryTimer = timer;
        timer.Start();
    }

    private void OnStartupRetryTick(DispatcherQueueTimer sender, object args)
    {
        if (_disposed || _iconAdded || ++_retryAttempts > MaxStartupRetries)
        {
            StopRetryTimer();
            return;
        }

        RegisterTrayIcon(_currentTooltip);
    }

    private void StopRetryTimer()
    {
        if (_retryTimer is null)
        {
            return;
        }

        _retryTimer.Stop();
        _retryTimer.Tick -= OnStartupRetryTick;
        _retryTimer = null;
    }

    private unsafe NotifyIconDataW CreateNotifyIconData() =>
        new()
        {
            cbSize = (uint)sizeof(NotifyIconDataW),
            hWnd = _messageHwnd,
            uID = 1,
        };

    private static unsafe void WriteFixedString(char* destination, int maxChars, string value)
    {
        int len = Math.Min(value.Length, maxChars - 1);
        for (int i = 0; i < len; i++)
        {
            destination[i] = value[i];
        }

        destination[len] = '\0';
    }

    private void HandleTrayEvent(uint trayEvent, nuint wParam)
    {
        if (_isVersion4)
        {
            if (trayEvent is NinSelect or NinKeySelect or WmLButtonDblClk)
            {
                _onOpenRequested();
            }
            else if (trayEvent == WmContextMenu)
            {
                int anchorX = unchecked((short)(wParam.ToUInt64() & 0xFFFF));
                int anchorY = unchecked((short)((wParam.ToUInt64() >> 16) & 0xFFFF));
                ShowContextMenu(anchorX, anchorY, useAnchorPoint: anchorX != 0 || anchorY != 0);
            }

            return;
        }

        if (trayEvent is WmLButtonDblClk or WmLButtonUp)
        {
            _onOpenRequested();
        }
        else if (trayEvent is WmRButtonUp or WmContextMenu)
        {
            ShowContextMenu(0, 0, useAnchorPoint: false);
        }
    }

    private void ShowContextMenu(int anchorX, int anchorY, bool useAnchorPoint)
    {
        if (_disposed || _isMenuOpen)
        {
            return;
        }

        nint menu = CreatePopupMenu();
        if (menu == nint.Zero)
        {
            return;
        }

        _isMenuOpen = true;
        try
        {
            bool isPaused = _isAiPausedProvider();
            _ = AppendMenuW(menu, MfString, CmdOpen, AppLocalization.Get("Tray_MenuOpen"));
            _ = AppendMenuW(menu, MfString, CmdRefresh, AppLocalization.Get("Tray_MenuRefresh"));
            _ = AppendMenuW(
                menu,
                MfString,
                CmdToggleAiPause,
                AppLocalization.Get(isPaused ? "Tray_MenuResumeAi" : "Tray_MenuPauseAi"));
            _ = AppendMenuW(menu, MfSeparator, 0, null);
            _ = AppendMenuW(menu, MfString, CmdExit, AppLocalization.Get("Tray_MenuExit"));

            _ = SetForegroundWindow(_messageHwnd);
            int x = anchorX;
            int y = anchorY;
            if (!useAnchorPoint && GetCursorPos(out PointStruct pt))
            {
                x = pt.X;
                y = pt.Y;
            }

            uint cmd = TrackPopupMenuEx(menu, TpmRightButton | TpmReturnCmd, x, y, _messageHwnd, nint.Zero);
            _ = PostMessageW(_messageHwnd, WmNull, 0, nint.Zero);

            switch (cmd)
            {
                case CmdOpen:
                    _onOpenRequested();
                    break;
                case CmdRefresh:
                    _onRefreshRequested();
                    break;
                case CmdToggleAiPause:
                    _onToggleAiPauseRequested();
                    break;
                case CmdExit:
                    _onExitRequested();
                    break;
            }
        }
        finally
        {
            _isMenuOpen = false;
            _ = DestroyMenu(menu);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint StaticWndProc(nint hWnd, uint msg, nuint wParam, nint lParam)
    {
        try
        {
            if (ActiveControllers.TryGetValue(hWnd, out TrayIconController? controller))
            {
                if (msg == WmTrayCallback)
                {
                    uint trayEvent = (uint)(lParam.ToInt64() & 0xFFFF);
                    controller.HandleTrayEvent(trayEvent, wParam);
                    return nint.Zero;
                }

                if (TaskbarCreatedMessage != 0 && msg == TaskbarCreatedMessage)
                {
                    controller.RegisterTrayIcon(controller._currentTooltip);
                    return nint.Zero;
                }
            }

            return DefWindowProcW(hWnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
            return nint.Zero;
        }
    }
}
