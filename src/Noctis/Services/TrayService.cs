using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Noctis.Interop;

namespace Noctis.Services;

/// <summary>
/// Native Windows system tray icon with crisp programmatic dark obsidian icon
/// and quick toggles for visibility, mode, auto-select, and clipboard watch.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _autoSelectItem;
    private readonly ToolStripMenuItem _clipboardItem;
    private readonly ToolStripMenuItem _modeItem;
    private readonly Icon _trayIcon;

    public event Action? ToggleVisibilityRequested;
    public event Action? ToggleModeRequested;
    public event Action<bool>? AutoSelectToggled;
    public event Action<bool>? ClipboardWatchToggled;
    public event Action? ExitRequested;

    public TrayService()
    {
        _trayIcon = CreateAppIcon(32);

        var menu = new ContextMenuStrip();
        var showItem = new ToolStripMenuItem("显示 / 隐藏 Noctis");
        showItem.Click += (_, _) => ToggleVisibilityRequested?.Invoke();

        _modeItem = new ToolStripMenuItem("切换迷你条 / 对照栏 (Alt+M)");
        _modeItem.Click += (_, _) => ToggleModeRequested?.Invoke();

        _autoSelectItem = new ToolStripMenuItem("划词即译") { CheckOnClick = true };
        _autoSelectItem.Click += (_, _) => AutoSelectToggled?.Invoke(_autoSelectItem.Checked);

        _clipboardItem = new ToolStripMenuItem("剪贴板监听") { CheckOnClick = true };
        _clipboardItem.Click += (_, _) => ClipboardWatchToggled?.Invoke(_clipboardItem.Checked);

        var exitItem = new ToolStripMenuItem("退出 Noctis");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(showItem);
        menu.Items.Add(_modeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_autoSelectItem);
        menu.Items.Add(_clipboardItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Noctis 翻译",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleVisibilityRequested?.Invoke();
        };
    }

    public void SyncState(bool autoSelect, bool clipboardWatch, string windowMode)
    {
        _autoSelectItem.Checked = autoSelect;
        _clipboardItem.Checked = clipboardWatch;
        _modeItem.Text = windowMode == "mini"
            ? "切换为侧边对照栏 (Alt+M)"
            : "切换为极简迷你条 (Alt+M)";
    }

    public static Icon CreateAppIcon(int size)
    {
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Antigravity matte charcoal rounded squircle background
        int pad = Math.Max(1, size / 16);
        int radius = size / 4;
        using var bgPath = CreateRoundedRect(new Rectangle(pad, pad, size - pad * 2, size - pad * 2), radius);
        using var bgBrush = new LinearGradientBrush(
            new Rectangle(0, 0, size, size),
            Color.FromArgb(255, 32, 33, 37),
            Color.FromArgb(255, 19, 19, 20),
            45f);
        g.FillPath(bgBrush, bgPath);

        using var borderPen = new Pen(Color.FromArgb(90, 138, 180, 248), Math.Max(1f, size / 24f));
        g.DrawPath(borderPen, bgPath);

        // Antigravity-inspired clean ascending chevron / delta mark
        float cx = size * 0.5f;
        float topY = size * 0.25f;
        float botY = size * 0.75f;
        float leftX = size * 0.26f;
        float rightX = size * 0.74f;
        using var markBrush = new LinearGradientBrush(
            new PointF(leftX, botY),
            new PointF(rightX, topY),
            Color.FromArgb(255, 138, 180, 248),
            Color.FromArgb(255, 197, 138, 249));
        using var markPen = new Pen(markBrush, Math.Max(2.2f, size * 0.12f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(markPen, [
            new PointF(leftX, botY),
            new PointF(cx, topY),
            new PointF(rightX, botY)
        ]);
        using var dotBrush = new SolidBrush(Color.FromArgb(255, 168, 199, 250));
        float dot = Math.Max(2.4f, size * 0.12f);
        g.FillEllipse(dotBrush, cx - dot * 0.5f, size * 0.58f - dot * 0.5f, dot, dot);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
