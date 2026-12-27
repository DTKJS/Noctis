using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Noctis.Interop;

namespace Noctis.Services;

/// <summary>
/// Handles global text capture via:
/// 1. Native Windows Clipboard Listener (WM_CLIPBOARDUPDATE)
/// 2. Global low-level mouse drag / double-click auto-selection (Xtranslator style)
/// 3. Global hotkey capture (Alt+Q)
/// Uses clipboard sequence-number verification and backup/restore so empty drags
/// never produce false triggers and user clipboards stay untouched on selection captures.
/// </summary>
public sealed class GlobalCaptureService : IDisposable
{
    private const int MaxCaptureLength = 25000;

    private readonly Dispatcher _dispatcher;
    private readonly uint _ownProcessId;
    private readonly NativeMethods.LowLevelMouseProc _mouseProc;
    private IntPtr _mouseHook = IntPtr.Zero;

    private bool _autoSelectEnabled;
    private bool _clipboardWatchEnabled;

    private int _isCapturing;
    private long _suppressClipboardUntilTick;
    private string _lastCapturedText = string.Empty;
    private long _lastCapturedTick;

    // Mouse gesture state (hook thread only)
    private bool _leftButtonDown;
    private NativeMethods.POINT _downPoint;
    private long _downTick;
    private NativeMethods.POINT _lastClickPoint;
    private long _lastClickTick;

    public event Action<string, string>? TextCaptured;

    public GlobalCaptureService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _ownProcessId = (uint)Environment.ProcessId;
        _mouseProc = MouseHookCallback;
    }

    public bool AutoSelectEnabled
    {
        get => _autoSelectEnabled;
        set
        {
            if (_autoSelectEnabled == value) return;
            _autoSelectEnabled = value;
            if (value) InstallMouseHook();
            else UninstallMouseHook();
        }
    }

    public bool ClipboardWatchEnabled
    {
        get => _clipboardWatchEnabled;
        set => _clipboardWatchEnabled = value;
    }

    public void IgnoreNextClipboardUpdate(int durationMs = 600)
    {
        Interlocked.Exchange(ref _suppressClipboardUntilTick, Environment.TickCount64 + durationMs);
    }

    public void OnClipboardUpdated()
    {
        if (!_clipboardWatchEnabled)
            return;

        if (Environment.TickCount64 < Interlocked.Read(ref _suppressClipboardUntilTick))
            return;

        if (Interlocked.CompareExchange(ref _isCapturing, 0, 0) != 0)
            return;

        string? text = TryGetClipboardTextSafe();
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxCaptureLength)
            return;

        EmitIfFresh(text, "clipboard");
    }

    public void TriggerHotkeyCapture()
    {
        _ = Task.Run(() => CaptureSelectionAsync("hotkey", waitForAltRelease: true));
    }

    private void InstallMouseHook()
    {
        if (_mouseHook != IntPtr.Zero) return;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = NativeMethods.GetModuleHandle(curModule?.ModuleName);
        _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
    }

    private void UninstallMouseHook()
    {
        if (_mouseHook == IntPtr.Zero) return;
        NativeMethods.UnhookWindowsHookEx(_mouseHook);
        _mouseHook = IntPtr.Zero;
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _autoSelectEnabled)
        {
            int msg = wParam.ToInt32();
            if (msg == NativeMethods.WM_LBUTTONDOWN)
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                _leftButtonDown = true;
                _downPoint = info.pt;
                _downTick = Environment.TickCount64;
            }
            else if (msg == NativeMethods.WM_RBUTTONDOWN || msg == NativeMethods.WM_MBUTTONDOWN)
            {
                _leftButtonDown = false;
            }
            else if (msg == NativeMethods.WM_LBUTTONUP && _leftButtonDown)
            {
                _leftButtonDown = false;
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                long now = Environment.TickCount64;
                long elapsed = now - _downTick;

                int dx = Math.Abs(info.pt.X - _downPoint.X);
                int dy = Math.Abs(info.pt.Y - _downPoint.Y);
                double dist = Math.Sqrt(dx * dx + dy * dy);

                bool isDrag = dist >= 12 && elapsed is >= 70 and <= 8000;
                bool isDoubleClick = dist <= 8
                    && (now - _lastClickTick) <= 450
                    && Math.Abs(info.pt.X - _lastClickPoint.X) <= 8
                    && Math.Abs(info.pt.Y - _lastClickPoint.Y) <= 8;

                if (dist <= 8)
                {
                    _lastClickPoint = info.pt;
                    _lastClickTick = now;
                }

                if (isDrag || isDoubleClick)
                {
                    var startPt = _downPoint;
                    // Never block the WH_MOUSE_LL callback; dispatch check asynchronously.
                    _ = Task.Run(() => TryAutoSelectFromPointAsync(startPt));
                }
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private async Task TryAutoSelectFromPointAsync(NativeMethods.POINT startPt)
    {
        // Ignore interactions inside Noctis itself.
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;
        NativeMethods.GetWindowThreadProcessId(fg, out uint fgPid);
        if (fgPid == _ownProcessId) return;

        // Skip dragging window titlebars, resize frames, or taskbar.
        IntPtr targetHwnd = NativeMethods.WindowFromPoint(startPt);
        if (targetHwnd != IntPtr.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(targetHwnd, out uint ptPid);
            if (ptPid == _ownProcessId) return;

            IntPtr lParam = (IntPtr)((startPt.Y << 16) | (startPt.X & 0xFFFF));
            IntPtr ok = NativeMethods.SendMessageTimeout(
                targetHwnd,
                NativeMethods.WM_NCHITTEST,
                IntPtr.Zero,
                lParam,
                NativeMethods.SMTO_ABORTIFHUNG,
                45,
                out IntPtr hitResult);

            if (ok != IntPtr.Zero && hitResult.ToInt32() != NativeMethods.HTCLIENT)
                return;
        }

        await Task.Delay(55).ConfigureAwait(false);
        await CaptureSelectionAsync("selection", waitForAltRelease: false).ConfigureAwait(false);
    }

    private async Task CaptureSelectionAsync(string trigger, bool waitForAltRelease)
    {
        if (Interlocked.CompareExchange(ref _isCapturing, 1, 0) != 0)
            return;

        try
        {
            if (waitForAltRelease)
            {
                // Give user a short moment to release Alt from Alt+Q so target app sees clean Ctrl+C.
                int waited = 0;
                while (waited < 240 && (NativeMethods.IsKeyDown(NativeMethods.VK_MENU) ||
                                        NativeMethods.IsKeyDown(NativeMethods.VK_LMENU) ||
                                        NativeMethods.IsKeyDown(NativeMethods.VK_RMENU)))
                {
                    await Task.Delay(20).ConfigureAwait(false);
                    waited += 20;
                }
            }

            // Backup previous text clipboard so selection capture doesn't clobber user's clipboard.
            string? backupText = null;
            bool hadTextBackup = false;
            await _dispatcher.InvokeAsync(() =>
            {
                try
                {
                    if (System.Windows.Clipboard.ContainsText())
                    {
                        backupText = System.Windows.Clipboard.GetText();
                        hadTextBackup = true;
                    }
                }
                catch { /* Clipboard may be locked transiently */ }
            });

            uint seqBefore = NativeMethods.GetClipboardSequenceNumber();
            IgnoreNextClipboardUpdate(800);

            NativeMethods.SendCtrlC();

            // Wait for target application to update clipboard (up to 240ms).
            bool updated = false;
            for (int i = 0; i < 12; i++)
            {
                await Task.Delay(20).ConfigureAwait(false);
                if (NativeMethods.GetClipboardSequenceNumber() != seqBefore)
                {
                    updated = true;
                    break;
                }
            }

            if (!updated)
                return;

            string? captured = null;
            await _dispatcher.InvokeAsync(() =>
            {
                captured = TryGetClipboardTextSafe();
                if (hadTextBackup && backupText is not null)
                {
                    try
                    {
                        IgnoreNextClipboardUpdate(500);
                        System.Windows.Clipboard.SetText(backupText);
                    }
                    catch { /* Ignore transient lock */ }
                }
            });

            if (string.IsNullOrWhiteSpace(captured) || captured.Length > MaxCaptureLength)
                return;

            EmitIfFresh(captured, trigger);
        }
        finally
        {
            Interlocked.Exchange(ref _isCapturing, 0);
        }
    }

    private void EmitIfFresh(string text, string trigger)
    {
        string trimmed = text.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return;

        long now = Environment.TickCount64;
        if (trigger != "hotkey"
            && string.Equals(trimmed, _lastCapturedText, StringComparison.Ordinal)
            && (now - _lastCapturedTick) < 1200)
        {
            return;
        }

        _lastCapturedText = trimmed;
        _lastCapturedTick = now;

        _dispatcher.BeginInvoke(() => TextCaptured?.Invoke(text, trigger));
    }

    private static string? TryGetClipboardTextSafe()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (System.Windows.Clipboard.ContainsText())
                    return System.Windows.Clipboard.GetText();
                return null;
            }
            catch
            {
                Thread.Sleep(15);
            }
        }
        return null;
    }

    public void Dispose()
    {
        UninstallMouseHook();
    }
}
