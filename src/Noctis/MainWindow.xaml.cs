using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Noctis.Core.Input;
using Noctis.Core.Settings;
using Noctis.Core.Text;
using Noctis.Core.Translation;
using Noctis.Interop;
using Noctis.Services;

namespace Noctis;

public partial class MainWindow : Window
{
    private const int HotkeyIdCapture = 9001;
    private const int HotkeyIdToggleMode = 9002;
    private const int HotkeyIdSpeak = 9003;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private readonly SettingsStore _settingsStore;
    private readonly TranslationOrchestrator _orchestrator;
    private readonly GlobalCaptureService _captureService;
    private readonly TrayService _trayService;
    private readonly OllamaService _ollamaService;
    private readonly LocalTtsService _ttsService;
    private readonly CancellationTokenSource _appLifetimeCts = new();

    private AppSettings _settings;
    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private CancellationTokenSource? _activeTranslationCts;
    private CancellationTokenSource? _activeTtsCts;
    private long _translationRequestSeq;
    private bool _webViewReady;
    private bool _isExiting;
    private bool _cleanedUp;
    private bool _applyingBounds;
    private bool _speakHotkeyRegistered;
    private string _speakHotkeyError = string.Empty;
    private bool _recordingHotkey;

    public MainWindow()
    {
        InitializeComponent();

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load();
        _orchestrator = new TranslationOrchestrator();
        _captureService = new GlobalCaptureService(Dispatcher);
        _trayService = new TrayService();
        _ollamaService = new OllamaService();
        _ttsService = new LocalTtsService();

        ApplyAppWindowIcon();

        _captureService.TextCaptured += OnGlobalTextCaptured;

        _trayService.ToggleVisibilityRequested += () => Dispatcher.Invoke(ToggleWindowVisibility);
        _trayService.ToggleModeRequested += () => Dispatcher.Invoke(ToggleWindowMode);
        _trayService.AutoSelectToggled += enabled => Dispatcher.Invoke(() =>
        {
            _settings.AutoSelectEnabled = enabled;
            ApplyCaptureSettings();
            SaveAndBroadcastSettings();
        });
        _trayService.ClipboardWatchToggled += enabled => Dispatcher.Invoke(() =>
        {
            _settings.ClipboardWatchEnabled = enabled;
            ApplyCaptureSettings();
            SaveAndBroadcastSettings();
        });
        _trayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        LocationChanged += OnBoundsChanged;
        SizeChanged += OnBoundsChanged;
        StateChanged += OnWindowStateChanged;
        if (System.Windows.Application.Current is not null)
        {
            System.Windows.Application.Current.SessionEnding += OnSessionEnding;
        }
    }

    private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e)
    {
        CleanupResources();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        bool maximized = WindowState == WindowState.Maximized;
        // Compensate for Windows frameless maximize overscan and drop resize margin when maximized
        RootGrid.Margin = maximized ? new Thickness(7) : new Thickness(0);
        WebView.Margin = maximized ? new Thickness(0) : new Thickness(4);
        PostToUi(new { type = "windowStateChanged", isMaximized = maximized });
    }

    private void ApplyAppWindowIcon()
    {
        using var icon = TrayService.CreateAppIcon(64);
        Icon = Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyWindowThemeChrome();

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        NativeMethods.AddClipboardFormatListener(_hwnd);

        // Register global shortcuts: Alt+Q (capture selection), Alt+M (toggle panel/mini mode), customizable speak hotkey
        NativeMethods.RegisterHotKey(_hwnd, HotkeyIdCapture, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x51);
        NativeMethods.RegisterHotKey(_hwnd, HotkeyIdToggleMode, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x4D);
        ApplySpeakHotkey();

        ApplyWindowModeAndBounds(initial: true);
        ApplyCaptureSettings();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Silently spin up local Ollama on demand when Noctis opens (no boot autostart needed)
        if (OllamaService.HasLocalOllamaProvider(_settings))
        {
            _ = PrestartOllamaAsync();
        }

        await InitializeWebViewAsync();
    }

    private async Task PrestartOllamaAsync()
    {
        try
        {
            string? baseUrl = OllamaService.GetFirstOllamaBaseUrl(_settings);
            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                await _ollamaService.EnsureRunningAsync(baseUrl, _appLifetimeCts.Token).ConfigureAwait(false);
            }
        }
        catch
        {
            // Non-fatal: translation flow will surface actionable error if Ollama is unavailable
        }
    }

    private async Task InitializeWebViewAsync()
    {
        string userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Noctis",
            "WebView2");

        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
        await WebView.EnsureCoreWebView2Async(env);

        var core = WebView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;

        string wwwroot = ResolveWebAssetsFolder();
        core.SetVirtualHostNameToFolderMapping(
            "noctis.local",
            wwwroot,
            CoreWebView2HostResourceAccessKind.Allow);

        core.WebMessageReceived += OnWebMessageReceived;
        core.Navigate("https://noctis.local/index.html");
    }

    /// <summary>
    /// Uses adjacent wwwroot folder during development; when running as a standalone
    /// single-file Noctis.exe, extracts embedded UI assets to %LOCALAPPDATA%\Noctis\ui.
    /// </summary>
    private static string ResolveWebAssetsFolder()
    {
        string devRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (File.Exists(Path.Combine(devRoot, "index.html")))
            return devRoot;

        string uiDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Noctis",
            "ui");
        Directory.CreateDirectory(uiDir);

        var asm = Assembly.GetExecutingAssembly();
        string[] files = ["index.html", "styles.css", "app.js"];
        foreach (string file in files)
        {
            using var stream = asm.GetManifestResourceStream($"wwwroot/{file}");
            if (stream is null) continue;

            string destPath = Path.Combine(uiDir, file);
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            byte[] data = ms.ToArray();

            bool needsWrite = !File.Exists(destPath) || new FileInfo(destPath).Length != data.Length;
            if (!needsWrite)
            {
                byte[] existing = File.ReadAllBytes(destPath);
                needsWrite = !existing.AsSpan().SequenceEqual(data);
            }

            if (needsWrite)
                File.WriteAllBytes(destPath, data);
        }

        return uiDir;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_CLIPBOARDUPDATE)
        {
            _captureService.OnClipboardUpdated();
            handled = true;
        }
        else if (msg == NativeMethods.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyIdCapture)
            {
                _captureService.TriggerHotkeyCapture();
                handled = true;
            }
            else if (id == HotkeyIdToggleMode)
            {
                ToggleWindowMode();
                handled = true;
            }
            else if (id == HotkeyIdSpeak)
            {
                if (!_recordingHotkey)
                {
                    PostToUi(new { type = "hotkeySpeak" });
                }
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void OnGlobalTextCaptured(string rawText, string trigger)
    {
        if (!IsVisible)
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
        }

        var cleanResult = _settings.PdfCleanEnabled
            ? PdfTextCleaner.Clean(rawText)
            : new PdfCleanResult(rawText.Trim(), false, 0, 0, 0);

        PostToUi(new
        {
            type = "capturedText",
            rawText = rawText.Trim(),
            cleanedText = cleanResult.Text,
            wasCleaned = cleanResult.WasModified,
            fixedLineBreaks = cleanResult.FixedLineBreaks,
            fixedHyphens = cleanResult.FixedHyphens,
            fixedLigatures = cleanResult.FixedLigatures,
            trigger
        });

        _ = StartTranslationAsync(
            cleanResult.Text,
            _settings.ActiveEngineId,
            _settings.SourceLanguage,
            _settings.TargetLanguage);
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            string type = root.GetProperty("type").GetString() ?? string.Empty;

            switch (type)
            {
                case "ready":
                    _webViewReady = true;
                    SendInitState();
                    break;

                case "dragStart":
                    if (_hwnd != IntPtr.Zero)
                    {
                        if (WindowState == WindowState.Maximized)
                            WindowState = WindowState.Normal;
                        if (_settings.DockSide != "none")
                        {
                            _settings.DockSide = "none";
                            SaveAndBroadcastSettings();
                        }
                        NativeMethods.ReleaseCapture();
                        NativeMethods.SendMessage(_hwnd, NativeMethods.WM_NCLBUTTONDOWN, (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
                    }
                    break;

                case "resizeStart":
                    if (_hwnd != IntPtr.Zero && WindowState == WindowState.Normal)
                    {
                        string edge = root.TryGetProperty("edge", out var edgeEl) ? edgeEl.GetString() ?? "" : "";
                        int ht = edge switch
                        {
                            "left" => NativeMethods.HTLEFT,
                            "right" => NativeMethods.HTRIGHT,
                            "top" => NativeMethods.HTTOP,
                            "bottom" => NativeMethods.HTBOTTOM,
                            "topLeft" => NativeMethods.HTTOPLEFT,
                            "topRight" => NativeMethods.HTTOPRIGHT,
                            "bottomLeft" => NativeMethods.HTBOTTOMLEFT,
                            "bottomRight" => NativeMethods.HTBOTTOMRIGHT,
                            _ => 0
                        };
                        if (ht != 0)
                        {
                            if (_settings.DockSide != "none")
                            {
                                _settings.DockSide = "none";
                                SaveAndBroadcastSettings();
                            }
                            NativeMethods.ReleaseCapture();
                            NativeMethods.SendMessage(_hwnd, NativeMethods.WM_NCLBUTTONDOWN, (IntPtr)ht, IntPtr.Zero);
                        }
                    }
                    break;

                case "toggleMaximize":
                    WindowState = WindowState == WindowState.Maximized
                        ? WindowState.Normal
                        : WindowState.Maximized;
                    break;

                case "translate":
                    string text = root.TryGetProperty("text", out var tEl) ? tEl.GetString() ?? "" : "";
                    string engineId = root.TryGetProperty("engineId", out var eEl) && !string.IsNullOrWhiteSpace(eEl.GetString())
                        ? eEl.GetString()!
                        : _settings.ActiveEngineId;
                    string srcLang = root.TryGetProperty("sourceLang", out var sEl) && !string.IsNullOrWhiteSpace(sEl.GetString())
                        ? sEl.GetString()!
                        : _settings.SourceLanguage;
                    string tgtLang = root.TryGetProperty("targetLang", out var tgEl) && !string.IsNullOrWhiteSpace(tgEl.GetString())
                        ? tgEl.GetString()!
                        : _settings.TargetLanguage;
                    _ = StartTranslationAsync(text, engineId, srcLang, tgtLang);
                    break;

                case "updateSettings":
                    HandleUpdateSettings(root);
                    break;

                case "toggleMode":
                    ToggleWindowMode();
                    break;

                case "dockWindow":
                    string side = root.TryGetProperty("side", out var sideEl) ? sideEl.GetString() ?? "none" : "none";
                    DockToSide(side);
                    break;

                case "copyText":
                    string copyText = root.TryGetProperty("text", out var cEl) ? cEl.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(copyText))
                    {
                        _captureService.IgnoreNextClipboardUpdate(900);
                        try { System.Windows.Clipboard.SetText(copyText); } catch { }
                    }
                    break;

                case "saveAzure":
                    HandleSaveAzure(root);
                    break;

                case "testAzure":
                    HandleTestAzure(root);
                    break;

                case "saveTencent":
                    HandleSaveTencent(root);
                    break;

                case "testTencent":
                    HandleTestTencent(root);
                    break;

                case "saveLlmProviders":
                    HandleSaveLlmProviders(root);
                    break;

                case "testLlmProvider":
                    HandleTestLlmProvider(root);
                    break;

                case "speak":
                    HandleSpeak(root);
                    break;

                case "stopSpeak":
                    StopActiveSpeak();
                    break;

                case "browseTtsModel":
                    HandleBrowseTtsModel();
                    break;

                case "setRecordingHotkey":
                    HandleSetRecordingHotkey(root);
                    break;

                case "setSpeakHotkey":
                    HandleSetSpeakHotkey(root);
                    break;

                case "resizeMini":
                    if (_settings.WindowMode == "mini" && root.TryGetProperty("height", out var hEl))
                    {
                        double targetH = Math.Clamp(hEl.GetDouble(), 108, 250);
                        if (Math.Abs(Height - targetH) > 4)
                        {
                            _applyingBounds = true;
                            Height = targetH;
                            _settings.MiniBounds.Height = targetH;
                            _applyingBounds = false;
                        }
                    }
                    break;

                case "windowAction":
                    string action = root.TryGetProperty("action", out var aEl) ? aEl.GetString() ?? "" : "";
                    HandleWindowAction(action);
                    break;
            }
        }
        catch (Exception ex)
        {
            PostToUi(new { type = "toast", message = $"操作失败：{ex.Message}", kind = "error" });
        }
    }

    private void HandleUpdateSettings(JsonElement root)
    {
        if (!root.TryGetProperty("patch", out var patch) || patch.ValueKind != JsonValueKind.Object)
            return;

        if (patch.TryGetProperty("alwaysOnTop", out var pin))
        {
            _settings.AlwaysOnTop = pin.GetBoolean();
            Topmost = _settings.AlwaysOnTop;
        }
        if (patch.TryGetProperty("autoSelectEnabled", out var autoSel))
            _settings.AutoSelectEnabled = autoSel.GetBoolean();
        if (patch.TryGetProperty("clipboardWatchEnabled", out var clip))
            _settings.ClipboardWatchEnabled = clip.GetBoolean();
        if (patch.TryGetProperty("pdfCleanEnabled", out var pdf))
            _settings.PdfCleanEnabled = pdf.GetBoolean();
        if (patch.TryGetProperty("privacyLockEnabled", out var priv))
        {
            _settings.PrivacyLockEnabled = priv.GetBoolean();
            if (_settings.PrivacyLockEnabled && TranslationOrchestrator.IsPublicConsumerEngine(_settings.ActiveEngineId))
            {
                if (_settings.Azure.IsConfigured)
                    _settings.ActiveEngineId = "azure";
                else if (_settings.Tencent.IsConfigured)
                    _settings.ActiveEngineId = "tencent";
                else if (_settings.LlmProviders.FirstOrDefault() is { } firstLlm)
                    _settings.ActiveEngineId = firstLlm.Id;
            }
        }
        if (patch.TryGetProperty("sourceCollapsed", out var col))
            _settings.SourceCollapsed = col.GetBoolean();
        if (patch.TryGetProperty("minimizeToTrayOnClose", out var tray))
            _settings.MinimizeToTrayOnClose = tray.GetBoolean();
        if (patch.TryGetProperty("fontSize", out var fs))
            _settings.FontSize = Math.Clamp(fs.GetInt32(), 12, 24);
        if (patch.TryGetProperty("chineseFontFamily", out var cff) && cff.GetString() is { } cffStr)
            _settings.ChineseFontFamily = cffStr.Trim();
        if (patch.TryGetProperty("englishFontFamily", out var eff) && eff.GetString() is { } effStr)
            _settings.EnglishFontFamily = effStr.Trim();
        if (patch.TryGetProperty("theme", out var th) && th.GetString() is { } thStr)
        {
            _settings.Theme = thStr is "light" ? "light" : "dark";
            ApplyWindowThemeChrome();
        }
        if (patch.TryGetProperty("sourceLanguage", out var sl) && sl.GetString() is { } slStr)
            _settings.SourceLanguage = slStr;
        if (patch.TryGetProperty("targetLanguage", out var tl) && tl.GetString() is { } tlStr)
            _settings.TargetLanguage = tlStr;
        if (patch.TryGetProperty("activeEngineId", out var eng) && eng.GetString() is { } engStr)
            _settings.ActiveEngineId = engStr;
        if (patch.TryGetProperty("ttsEngine", out var te) && te.GetString() is { } teStr)
            _settings.TtsEngine = teStr is "system" ? "system" : "melo";
        if (patch.TryGetProperty("ttsModelPath", out var tmp) && tmp.GetString() is { } tmpStr)
            _settings.TtsModelPath = tmpStr.Trim();
        if (patch.TryGetProperty("ttsSpeed", out var tsp))
            _settings.TtsSpeed = Math.Clamp(Math.Round(tsp.GetDouble(), 2), 0.7, 1.5);

        ApplyCaptureSettings();
        SaveAndBroadcastSettings();
    }

    private void HandleSaveAzure(JsonElement root)
    {
        string apiKey = root.TryGetProperty("apiKey", out var kEl) ? (kEl.GetString() ?? "").Trim() : "";
        string regionRaw = root.TryGetProperty("region", out var rEl) ? (rEl.GetString() ?? "").Trim() : "global";
        bool selectEngine = root.TryGetProperty("selectEngine", out var sEl) && sEl.GetBoolean();

        _settings.Azure.ApiKey = apiKey;
        _settings.Azure.Region = AzureTranslatorEngine.NormalizeRegion(regionRaw);

        if (selectEngine && _settings.Azure.IsConfigured)
        {
            _settings.ActiveEngineId = "azure";
        }
        else if (!_settings.Azure.IsConfigured && _settings.ActiveEngineId == "azure")
        {
            _settings.ActiveEngineId = _settings.Tencent.IsConfigured
                ? "tencent"
                : (_settings.LlmProviders.FirstOrDefault()?.Id ?? "bilibili");
        }

        SaveAndBroadcastSettings();
        PostToUi(new
        {
            type = "toast",
            message = _settings.Azure.IsConfigured ? "Azure 官方无痕通道已保存" : "已清除 Azure 密钥",
            kind = "success"
        });
    }

    private async void HandleTestAzure(JsonElement root)
    {
        string apiKey = root.TryGetProperty("apiKey", out var kEl) ? (kEl.GetString() ?? "").Trim() : "";
        string regionRaw = root.TryGetProperty("region", out var rEl) ? (rEl.GetString() ?? "").Trim() : "global";

        var cfg = new AzureTranslatorConfig
        {
            ApiKey = apiKey,
            Region = AzureTranslatorEngine.NormalizeRegion(regionRaw)
        };

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            string msg = await _orchestrator.TestAzureAsync(cfg, cts.Token);
            PostToUi(new { type = "azureTestResult", ok = true, message = msg });
        }
        catch (Exception ex)
        {
            PostToUi(new { type = "azureTestResult", ok = false, message = ex.Message });
        }
    }

    private void HandleSaveTencent(JsonElement root)
    {
        string secretId = root.TryGetProperty("secretId", out var idEl) ? (idEl.GetString() ?? "").Trim() : "";
        string secretKey = root.TryGetProperty("secretKey", out var kEl) ? (kEl.GetString() ?? "").Trim() : "";
        string regionRaw = root.TryGetProperty("region", out var rEl) ? (rEl.GetString() ?? "").Trim() : "ap-beijing";
        bool selectEngine = root.TryGetProperty("selectEngine", out var sEl) && sEl.GetBoolean();

        _settings.Tencent.SecretId = secretId;
        _settings.Tencent.SecretKey = secretKey;
        _settings.Tencent.Region = TencentTmtEngine.NormalizeRegion(regionRaw);

        if (selectEngine && _settings.Tencent.IsConfigured)
        {
            _settings.ActiveEngineId = "tencent";
        }
        else if (!_settings.Tencent.IsConfigured && _settings.ActiveEngineId == "tencent")
        {
            _settings.ActiveEngineId = _settings.Azure.IsConfigured
                ? "azure"
                : (_settings.LlmProviders.FirstOrDefault()?.Id ?? "bilibili");
        }

        SaveAndBroadcastSettings();
        PostToUi(new
        {
            type = "toast",
            message = _settings.Tencent.IsConfigured ? "腾讯云 TMT 官方接口已保存" : "已清除腾讯云密钥",
            kind = "success"
        });
    }

    private async void HandleTestTencent(JsonElement root)
    {
        string secretId = root.TryGetProperty("secretId", out var idEl) ? (idEl.GetString() ?? "").Trim() : "";
        string secretKey = root.TryGetProperty("secretKey", out var kEl) ? (kEl.GetString() ?? "").Trim() : "";
        string regionRaw = root.TryGetProperty("region", out var rEl) ? (rEl.GetString() ?? "").Trim() : "ap-beijing";

        var cfg = new TencentTranslatorConfig
        {
            SecretId = secretId,
            SecretKey = secretKey,
            Region = TencentTmtEngine.NormalizeRegion(regionRaw)
        };

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            string msg = await _orchestrator.TestTencentAsync(cfg, cts.Token);
            PostToUi(new { type = "tencentTestResult", ok = true, message = msg });
        }
        catch (Exception ex)
        {
            PostToUi(new { type = "tencentTestResult", ok = false, message = ex.Message });
        }
    }

    private void HandleSaveLlmProviders(JsonElement root)
    {
        if (!root.TryGetProperty("providers", out var pEl))
            return;

        var providers = JsonSerializer.Deserialize<List<LlmProviderConfig>>(pEl.GetRawText(), JsonOptions) ?? [];
        _settings.LlmProviders = providers;

        if (root.TryGetProperty("selectEngineId", out var selEl) && selEl.GetString() is { } selId && !string.IsNullOrWhiteSpace(selId))
        {
            _settings.ActiveEngineId = selId;
        }

        SaveAndBroadcastSettings();
        if (OllamaService.HasLocalOllamaProvider(_settings))
        {
            _ = PrestartOllamaAsync();
        }
        PostToUi(new { type = "toast", message = "模型配置已保存", kind = "success" });
    }

    private async void HandleTestLlmProvider(JsonElement root)
    {
        string testId = root.TryGetProperty("testId", out var idEl) ? idEl.GetString() ?? "" : "";
        if (!root.TryGetProperty("provider", out var pEl))
            return;

        var config = JsonSerializer.Deserialize<LlmProviderConfig>(pEl.GetRawText(), JsonOptions);
        if (config is null) return;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            if (OllamaService.IsOllamaUrl(config.BaseUrl))
            {
                await _ollamaService.EnsureRunningAsync(config.BaseUrl, cts.Token);
            }
            string msg = await _orchestrator.TestLlmProviderAsync(config, cts.Token);
            PostToUi(new { type = "llmTestResult", testId, ok = true, message = msg });
        }
        catch (Exception ex)
        {
            PostToUi(new { type = "llmTestResult", testId, ok = false, message = ex.Message });
        }
    }

    private void ApplySpeakHotkey()
    {
        if (_hwnd != IntPtr.Zero)
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyIdSpeak);

        _speakHotkeyRegistered = false;
        _speakHotkeyError = string.Empty;

        if (_hwnd == IntPtr.Zero || _recordingHotkey || string.IsNullOrWhiteSpace(_settings.SpeakHotkey))
            return;

        if (!HotkeySpec.TryParse(_settings.SpeakHotkey, out var spec, out string parseErr))
        {
            _speakHotkeyError = parseErr;
            return;
        }

        if (IsReservedBuiltInHotkey(spec))
        {
            _speakHotkeyError = $"与内置快捷键 {spec.CanonicalText} 冲突，请换一个组合";
            return;
        }

        bool ok = NativeMethods.RegisterHotKey(
            _hwnd,
            HotkeyIdSpeak,
            spec.Modifiers | NativeMethods.MOD_NOREPEAT,
            spec.VirtualKey);

        _speakHotkeyRegistered = ok;
        if (!ok)
            _speakHotkeyError = $"快捷键 {spec.CanonicalText} 已被其他软件占用，请换一个组合";
    }

    private static bool IsReservedBuiltInHotkey(HotkeySpec spec)
    {
        return spec.Modifiers == HotkeySpec.ModAlt && spec.VirtualKey is 0x51 or 0x4D;
    }

    private void HandleSetRecordingHotkey(JsonElement root)
    {
        bool active = root.TryGetProperty("active", out var aEl) && aEl.GetBoolean();
        _recordingHotkey = active;
        if (_hwnd != IntPtr.Zero)
        {
            if (active)
                NativeMethods.UnregisterHotKey(_hwnd, HotkeyIdSpeak);
            else
                ApplySpeakHotkey();
        }
    }

    private void HandleSetSpeakHotkey(JsonElement root)
    {
        string raw = root.TryGetProperty("hotkey", out var hEl) ? (hEl.GetString() ?? "").Trim() : "";
        _recordingHotkey = false;

        if (string.IsNullOrWhiteSpace(raw))
        {
            _settings.SpeakHotkey = string.Empty;
            ApplySpeakHotkey();
            SaveAndBroadcastSettings();
            PostToUi(new { type = "toast", message = "已关闭全局朗读快捷键", kind = "info" });
            return;
        }

        if (!HotkeySpec.TryParse(raw, out var spec, out string parseErr))
        {
            ApplySpeakHotkey();
            SaveAndBroadcastSettings();
            PostToUi(new { type = "toast", message = parseErr, kind = "error" });
            return;
        }

        if (IsReservedBuiltInHotkey(spec))
        {
            ApplySpeakHotkey();
            SaveAndBroadcastSettings();
            PostToUi(new { type = "toast", message = $"与内置快捷键 {spec.CanonicalText}（划词 / 迷你条）冲突，请换一个组合", kind = "error" });
            return;
        }

        _settings.SpeakHotkey = spec.CanonicalText;
        ApplySpeakHotkey();
        SaveAndBroadcastSettings();

        if (_speakHotkeyRegistered)
        {
            PostToUi(new { type = "toast", message = $"朗读快捷键已设为 {spec.CanonicalText}", kind = "success" });
        }
        else if (!string.IsNullOrEmpty(_speakHotkeyError))
        {
            PostToUi(new { type = "toast", message = _speakHotkeyError, kind = "error" });
        }
    }

    private void HandleBrowseTtsModel()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择 MeloTTS (vits-melo-tts-zh_en) 模型文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        string currentPath = !string.IsNullOrWhiteSpace(_settings.TtsModelPath)
            ? _settings.TtsModelPath
            : _ttsService.GetStatus(_settings.TtsModelPath).ResolvedModelPath;
        if (!string.IsNullOrWhiteSpace(currentPath) && Directory.Exists(currentPath))
            dialog.SelectedPath = currentPath;

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            _settings.TtsModelPath = dialog.SelectedPath.Trim();
            SaveAndBroadcastSettings();
            var status = _ttsService.GetStatus(_settings.TtsModelPath);
            PostToUi(new
            {
                type = "toast",
                message = status.Available ? "MeloTTS 本地语音模型已就绪" : "所选目录未找到 model.onnx / tokens.txt / lexicon.txt",
                kind = status.Available ? "success" : "error"
            });
        }
    }

    private void StopActiveSpeak()
    {
        _activeTtsCts?.Cancel();
        _activeTtsCts?.Dispose();
        _activeTtsCts = null;
    }

    private void HandleSpeak(JsonElement root)
    {
        StopActiveSpeak();

        string text = root.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";
        string target = root.TryGetProperty("target", out var tgtEl) ? (tgtEl.GetString() ?? "result") : "result";
        long requestId = root.TryGetProperty("requestId", out var idEl) && idEl.TryGetInt64(out long parsed) ? parsed : 0;

        if (string.IsNullOrWhiteSpace(text))
        {
            PostToUi(new { type = "ttsSynthesisComplete", requestId, target });
            return;
        }

        if (_settings.TtsEngine == "system")
        {
            PostToUi(new { type = "ttsFallbackSystem", requestId, target, text, reason = "configured" });
            return;
        }

        var cts = new CancellationTokenSource();
        _activeTtsCts = cts;
        var ct = cts.Token;
        string modelPath = _settings.TtsModelPath;
        double speed = _settings.TtsSpeed;

        _ = Task.Run(async () =>
        {
            try
            {
                bool synthesized = await _ttsService.SynthesizeStreamingAsync(
                    text,
                    modelPath,
                    speed,
                    (idx, total, wavBase64, sampleRate) =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            Dispatcher.BeginInvoke(() =>
                            {
                                if (!ct.IsCancellationRequested)
                                {
                                    PostToUi(new
                                    {
                                        type = "ttsChunk",
                                        requestId,
                                        target,
                                        index = idx,
                                        total,
                                        wavBase64,
                                        sampleRate
                                    });
                                }
                            });
                        }
                        return Task.CompletedTask;
                    },
                    ct).ConfigureAwait(false);

                if (ct.IsCancellationRequested)
                    return;

                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    if (synthesized)
                    {
                        PostToUi(new { type = "ttsSynthesisComplete", requestId, target });
                    }
                    else
                    {
                        PostToUi(new { type = "ttsFallbackSystem", requestId, target, text, reason = "missingModel" });
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // Canceled by Stop or newer playback request
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            PostToUi(new { type = "ttsError", requestId, target, message = $"本地语音合成失败：{ex.Message}" });
                        }
                    });
                }
            }
        }, ct);
    }

    private async Task StartTranslationAsync(string text, string engineId, string sourceLang, string targetLang)
    {
        _activeTranslationCts?.Cancel();
        _activeTranslationCts?.Dispose();
        _activeTranslationCts = new CancellationTokenSource();
        var ct = _activeTranslationCts.Token;

        long reqId = Interlocked.Increment(ref _translationRequestSeq);

        if (string.IsNullOrWhiteSpace(text))
        {
            PostToUi(new { type = "translateClear", requestId = reqId });
            return;
        }

        string resolvedTarget = LanguageHelper.ResolveTargetLanguage(text, sourceLang, targetLang);
        var engines = _orchestrator.GetEngines(_settings);
        if (engines.Count == 0)
        {
            PostToUi(new
            {
                type = "translateError",
                requestId = reqId,
                message = "隐私保护锁已开启，请先在设置中填写 Azure 官方无痕密钥或自定义 AI / 本地模型。"
            });
            return;
        }

        var engineDesc = engines.FirstOrDefault(e => e.Id == engineId) ?? engines[0];

        PostToUi(new
        {
            type = "translateStart",
            requestId = reqId,
            engineId = engineDesc.Id,
            engineName = engineDesc.Name,
            supportsStreaming = engineDesc.SupportsStreaming,
            resolvedTarget
        });

        try
        {
            string? ollamaUrl = OllamaService.GetOllamaBaseUrlForEngine(_settings, engineDesc.Id);
            if (!string.IsNullOrWhiteSpace(ollamaUrl))
            {
                await _ollamaService.EnsureRunningAsync(ollamaUrl, ct);
            }

            var req = new TranslationRequest(text, sourceLang, targetLang, engineDesc.Id);
            var result = await _orchestrator.TranslateAsync(
                req,
                _settings,
                delta => Dispatcher.BeginInvoke(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        PostToUi(new { type = "translateDelta", requestId = reqId, delta });
                    }
                }),
                ct);

            if (!ct.IsCancellationRequested)
            {
                PostToUi(new
                {
                    type = "translateComplete",
                    requestId = reqId,
                    translatedText = result.TranslatedText,
                    engineId = result.EngineId,
                    engineName = result.EngineName,
                    detectedSource = result.DetectedSourceLanguage,
                    resolvedTarget = result.ResolvedTargetLanguage,
                    elapsedMs = result.ElapsedMs
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer translation request
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                PostToUi(new { type = "translateError", requestId = reqId, message = ex.Message });
            }
        }
    }

    private void ToggleWindowMode()
    {
        SaveCurrentBounds();
        _settings.WindowMode = _settings.WindowMode == "panel" ? "mini" : "panel";
        ApplyWindowModeAndBounds(initial: false);
        SaveAndBroadcastSettings();
    }

    private void DockToSide(string side)
    {
        _settings.DockSide = side is "right" or "left" ? side : "none";
        if (_settings.DockSide != "none")
        {
            var wa = GetCurrentWorkAreaDip();
            const double margin = 12;

            _applyingBounds = true;
            if (_settings.WindowMode == "panel")
            {
                Width = Math.Clamp(_settings.PanelBounds.Width > 0 ? _settings.PanelBounds.Width : 420, 340, Math.Min(560, wa.Width * 0.45));
                Height = Math.Max(480, wa.Height - margin * 2);
                Top = wa.Top + margin;
                Left = _settings.DockSide == "right"
                    ? wa.Right - Width - margin
                    : wa.Left + margin;
            }
            else
            {
                Width = Math.Clamp(_settings.MiniBounds.Width > 0 ? _settings.MiniBounds.Width : 560, 400, Math.Min(760, wa.Width - margin * 2));
                Height = Math.Clamp(_settings.MiniBounds.Height > 0 ? _settings.MiniBounds.Height : 124, 108, 240);
                Top = wa.Bottom - Height - margin;
                Left = _settings.DockSide == "right"
                    ? wa.Right - Width - margin
                    : wa.Left + margin;
            }
            _applyingBounds = false;
            SaveCurrentBounds();
        }
        SaveAndBroadcastSettings();
    }

    private void ApplyWindowModeAndBounds(bool initial)
    {
        _applyingBounds = true;
        try
        {
            Topmost = _settings.AlwaysOnTop;
            var wa = GetCurrentWorkAreaDip();
            const double margin = 12;

            if (_settings.WindowMode == "mini")
            {
                MinWidth = 340;
                MinHeight = 104;
                MaxHeight = double.PositiveInfinity;

                double w = _settings.MiniBounds.Width > 0 ? _settings.MiniBounds.Width : 560;
                double h = _settings.MiniBounds.Height > 0 ? _settings.MiniBounds.Height : 124;
                Width = Math.Clamp(w, MinWidth, Math.Max(MinWidth, wa.Width - margin * 2));
                Height = Math.Clamp(h, MinHeight, Math.Max(MinHeight, wa.Height - margin * 2));

                if (!_settings.MiniBounds.Left.HasValue || !_settings.MiniBounds.Top.HasValue)
                {
                    Left = wa.Left + (wa.Width - Width) / 2;
                    Top = wa.Bottom - Height - 28;
                }
                else
                {
                    Left = ClampToArea(_settings.MiniBounds.Left.Value, wa.Left, wa.Right - Width);
                    Top = ClampToArea(_settings.MiniBounds.Top.Value, wa.Top, wa.Bottom - Height);
                }
            }
            else
            {
                MinWidth = 340;
                MinHeight = 360;
                MaxHeight = double.PositiveInfinity;

                if (_settings.DockSide is "right" or "left")
                {
                    double w = _settings.PanelBounds.Width > 0 ? _settings.PanelBounds.Width : 420;
                    Width = Math.Clamp(w, MinWidth, Math.Min(600, wa.Width * 0.5));
                    Height = Math.Max(480, wa.Height - margin * 2);
                    Top = wa.Top + margin;
                    Left = _settings.DockSide == "right"
                        ? wa.Right - Width - margin
                        : wa.Left + margin;
                }
                else
                {
                    double w = _settings.PanelBounds.Width > 0 ? _settings.PanelBounds.Width : 420;
                    double h = _settings.PanelBounds.Height > 0 ? _settings.PanelBounds.Height : 640;
                    Width = Math.Clamp(w, MinWidth, Math.Max(MinWidth, wa.Width - margin * 2));
                    Height = Math.Clamp(h, MinHeight, Math.Max(MinHeight, wa.Height - margin * 2));

                    if (!_settings.PanelBounds.Left.HasValue || !_settings.PanelBounds.Top.HasValue)
                    {
                        Left = wa.Right - Width - 24;
                        Top = wa.Top + (wa.Height - Height) / 2;
                    }
                    else
                    {
                        Left = ClampToArea(_settings.PanelBounds.Left.Value, wa.Left, wa.Right - Width);
                        Top = ClampToArea(_settings.PanelBounds.Top.Value, wa.Top, wa.Bottom - Height);
                    }
                }
            }
        }
        finally
        {
            _applyingBounds = false;
        }

        if (!initial)
            _trayService.SyncState(_settings.AutoSelectEnabled, _settings.ClipboardWatchEnabled, _settings.WindowMode);
    }

    private Rect GetCurrentWorkAreaDip()
    {
        var screen = _hwnd != IntPtr.Zero
            ? System.Windows.Forms.Screen.FromHandle(_hwnd)
            : System.Windows.Forms.Screen.PrimaryScreen;

        if (screen is null)
            return SystemParameters.WorkArea;

        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        var wa = screen.WorkingArea;
        return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
    }

    private static double ClampToArea(double value, double min, double max)
    {
        if (max < min) return min;
        return Math.Clamp(value, min, max);
    }

    private void OnBoundsChanged(object? sender, EventArgs e)
    {
        if (_applyingBounds || !IsLoaded || WindowState != WindowState.Normal)
            return;
        SaveCurrentBounds();
    }

    private void SaveCurrentBounds()
    {
        if (WindowState != WindowState.Normal) return;
        var target = _settings.WindowMode == "mini" ? _settings.MiniBounds : _settings.PanelBounds;
        if (double.IsFinite(Left)) target.Left = Left;
        if (double.IsFinite(Top)) target.Top = Top;
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        if (double.IsFinite(w) && w > 0) target.Width = w;
        if (double.IsFinite(h) && h > 0) target.Height = h;
    }

    private void ApplyCaptureSettings()
    {
        _captureService.AutoSelectEnabled = _settings.AutoSelectEnabled;
        _captureService.ClipboardWatchEnabled = _settings.ClipboardWatchEnabled;
        _trayService.SyncState(_settings.AutoSelectEnabled, _settings.ClipboardWatchEnabled, _settings.WindowMode);
    }

    private void ApplyWindowThemeChrome()
    {
        bool isDark = _settings.Theme != "light";
        NativeMethods.ApplyWin11DarkChrome(_hwnd, isDark);
        var bg = isDark
            ? System.Windows.Media.Color.FromRgb(19, 19, 20)
            : System.Windows.Media.Color.FromRgb(255, 255, 255);
        var brush = new SolidColorBrush(bg);
        Background = brush;
        RootGrid.Background = brush;
        WebView.DefaultBackgroundColor = isDark
            ? System.Drawing.Color.FromArgb(255, 19, 19, 20)
            : System.Drawing.Color.FromArgb(255, 255, 255, 255);
    }

    private sealed record SystemFontEntry(string DisplayName, string CssFamily, string[] LocalNames, bool IsCjk);

    private static List<SystemFontEntry> GetInstalledSystemFonts()
    {
        var zhCn = XmlLanguage.GetLanguage("zh-cn");
        var enUs = XmlLanguage.GetLanguage("en-us");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<SystemFontEntry>();

        foreach (var family in System.Windows.Media.Fonts.SystemFontFamilies)
        {
            string enName = family.FamilyNames.TryGetValue(enUs, out var en) && !string.IsNullOrWhiteSpace(en)
                ? en.Trim()
                : family.Source.Trim();
            string zhName = family.FamilyNames.TryGetValue(zhCn, out var zh) && !string.IsNullOrWhiteSpace(zh)
                ? zh.Trim()
                : enName;

            if (string.IsNullOrWhiteSpace(enName) || !seen.Add(enName))
                continue;

            bool hasCjkName = zhName.Any(c => c >= '\u4E00' && c <= '\u9FFF');
            string[] localNames = string.Equals(zhName, enName, StringComparison.OrdinalIgnoreCase)
                ? [enName]
                : [zhName, enName];
            string cssFamily = string.Join(", ", localNames.Select(n => $"\"{n}\""));

            list.Add(new SystemFontEntry(zhName, cssFamily, localNames, hasCjkName));
        }

        return list
            .OrderByDescending(f => f.IsCjk)
            .ThenBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void SendInitState()
    {
        PostToUi(new
        {
            type = "initState",
            settings = _settings,
            engines = _orchestrator.GetEngines(_settings),
            languages = LanguageHelper.Languages,
            systemFonts = GetInstalledSystemFonts(),
            ttsStatus = _ttsService.GetStatus(_settings.TtsModelPath),
            speakHotkeyStatus = new { registered = _speakHotkeyRegistered, error = _speakHotkeyError }
        });
    }

    private void SaveAndBroadcastSettings()
    {
        _settingsStore.Save(_settings);
        _trayService.SyncState(_settings.AutoSelectEnabled, _settings.ClipboardWatchEnabled, _settings.WindowMode);
        PostToUi(new
        {
            type = "settingsUpdated",
            settings = _settings,
            engines = _orchestrator.GetEngines(_settings),
            ttsStatus = _ttsService.GetStatus(_settings.TtsModelPath),
            speakHotkeyStatus = new { registered = _speakHotkeyRegistered, error = _speakHotkeyError }
        });
    }

    private void HandleWindowAction(string action)
    {
        switch (action)
        {
            case "minimize":
                WindowState = WindowState.Minimized;
                break;
            case "hide":
                Hide();
                break;
            case "close":
                if (_settings.MinimizeToTrayOnClose)
                    Hide();
                else
                    ExitApplication();
                break;
            case "exit":
                ExitApplication();
                break;
        }
    }

    private void ToggleWindowVisibility()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            Hide();
        }
        else
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            if (_hwnd != IntPtr.Zero)
                NativeMethods.SetForegroundWindow(_hwnd);
        }
    }

    private void PostToUi(object payload)
    {
        if (!_webViewReady || WebView.CoreWebView2 is null)
            return;

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        WebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        SaveCurrentBounds();
        _settingsStore.Save(_settings);

        if (!_isExiting && _settings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        CleanupResources();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        SaveCurrentBounds();
        _settingsStore.Save(_settings);
        CleanupResources();
        System.Windows.Application.Current.Shutdown();
    }

    private void CleanupResources()
    {
        if (_cleanedUp)
            return;
        _cleanedUp = true;

        if (System.Windows.Application.Current is not null)
        {
            System.Windows.Application.Current.SessionEnding -= OnSessionEnding;
        }

        _appLifetimeCts.Cancel();
        _appLifetimeCts.Dispose();
        _activeTranslationCts?.Cancel();
        _activeTranslationCts?.Dispose();
        StopActiveSpeak();
        _ttsService.Dispose();
        _ollamaService.Dispose();
        _captureService.Dispose();
        _trayService.Dispose();
        _orchestrator.Dispose();

        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(_hwnd);
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyIdCapture);
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyIdToggleMode);
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyIdSpeak);
        }
        _hwndSource?.RemoveHook(WndProc);
    }
}
