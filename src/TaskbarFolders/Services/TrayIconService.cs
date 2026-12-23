using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using Mark.TaskbarFolders.Helpers;
using Mark.TaskbarFolders.Resources;

namespace Mark.TaskbarFolders.Services;

public sealed class TrayIconService : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private Icon? _icon;
    private ContextMenuStrip? _menu;
    private Font? _menuFont;
    private ToolStripMenuItem? _openItem;
    private ToolStripSeparator? _separator;
    private ToolStripMenuItem? _exitItem;
    private int _appliedDpi;
    private Action? _onOpenEditor;
    private Action? _onExit;
    private bool _disposed;

    public void Initialize(Action onOpenEditor, Action onExit)
    {
        ArgumentNullException.ThrowIfNull(onOpenEditor);
        ArgumentNullException.ThrowIfNull(onExit);

        _onOpenEditor = onOpenEditor;
        _onExit = onExit;
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
        {
            return;
        }

        if (!visible)
        {
            if (_notifyIcon is not null)
            {
                _notifyIcon.Visible = false;
            }

            return;
        }

        EnsureCreated();
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = true;
        }
    }

    private void EnsureCreated()
    {
        if (_notifyIcon is not null)
        {
            return;
        }

        _icon = LoadAppIcon();
        _menuFont = CreateMenuFont();
        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Font = _menuFont,
            Renderer = new TrayMenuRenderer()
        };

        _openItem = new ToolStripMenuItem(Strings.Get("TrayOpenEditor"))
        {
            AutoSize = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        _openItem.Click += (_, _) => _onOpenEditor?.Invoke();

        _separator = new ToolStripSeparator
        {
            Margin = Padding.Empty
        };

        _exitItem = new ToolStripMenuItem(Strings.Get("TrayExit"))
        {
            AutoSize = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        _exitItem.Click += (_, _) => _onExit?.Invoke();

        _menu.Items.Add(_openItem);
        _menu.Items.Add(_separator);
        _menu.Items.Add(_exitItem);

        ApplyMenuSpacing();
        _menu.Opening += (_, _) =>
        {
            ApplyMenuSpacing();
            SyncMenuItemWidths();
        };
        _menu.LayoutCompleted += (_, _) => SyncMenuItemWidths();

        _notifyIcon = new NotifyIcon
        {
            Text = Strings.Get("AppTitle"),
            Icon = _icon,
            Visible = false
        };
        _notifyIcon.MouseUp += OnNotifyIconMouseUp;
        _notifyIcon.DoubleClick += (_, _) => _onOpenEditor?.Invoke();
    }

    private void OnNotifyIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || _menu is null)
        {
            return;
        }

        ApplyMenuSpacing();
        SyncMenuItemWidths();

        // Foreground the menu handle so clicking outside dismisses the popup.
        _ = _menu.Handle;
        NativeMethods.SetForegroundWindow(_menu.Handle);
        _menu.Show(Cursor.Position, ToolStripDropDownDirection.BelowRight);
    }

    private void ApplyMenuSpacing()
    {
        if (_menu is null || _openItem is null || _separator is null || _exitItem is null || _menuFont is null)
        {
            return;
        }

        var dpi = _menu.DeviceDpi > 0 ? _menu.DeviceDpi : 96;
        if (_appliedDpi == dpi)
        {
            return;
        }

        _appliedDpi = dpi;
        _menu.Padding = ScalePadding(2, 2, 2, 2, dpi);

        var horizontalPadding = ScaleValue(12, dpi);
        var itemHeight = ScaleValue(28, dpi);
        var openWidth = TextRenderer.MeasureText(_openItem.Text, _menuFont).Width;
        var exitWidth = TextRenderer.MeasureText(_exitItem.Text, _menuFont).Width;
        var itemWidth = Math.Max(openWidth, exitWidth) + (horizontalPadding * 2);

        _openItem.Size = new System.Drawing.Size(itemWidth, itemHeight);
        _exitItem.Size = new System.Drawing.Size(itemWidth, itemHeight);
    }

    private void SyncMenuItemWidths()
    {
        if (_menu is null || _openItem is null || _exitItem is null)
        {
            return;
        }

        var targetWidth = _menu.DisplayRectangle.Width;
        if (targetWidth <= 0)
        {
            return;
        }

        if (_openItem.Width != targetWidth)
        {
            _openItem.Width = targetWidth;
        }

        if (_exitItem.Width != targetWidth)
        {
            _exitItem.Width = targetWidth;
        }
    }

    private static int ScaleValue(int value, int dpi)
    {
        return (int)Math.Round(value * (dpi / 96f));
    }

    private static Padding ScalePadding(int left, int top, int right, int bottom, int dpi)
    {
        return new Padding(
            ScaleValue(left, dpi),
            ScaleValue(top, dpi),
            ScaleValue(right, dpi),
            ScaleValue(bottom, dpi));
    }

    private sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item is ToolStripMenuItem)
            {
                if (!e.Item.Selected)
                {
                    return;
                }

                var rect = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
                using var brush = new SolidBrush(GetHoverBackgroundColor());
                e.Graphics.FillRectangle(brush, rect);
                return;
            }

            base.OnRenderMenuItemBackground(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item is ToolStripMenuItem)
            {
                var dpi = e.ToolStrip?.DeviceDpi > 0 ? e.ToolStrip.DeviceDpi : 96;
                var horizontalPadding = ScaleValue(12, dpi);
                var rect = new Rectangle(
                    horizontalPadding,
                    0,
                    Math.Max(0, e.Item.Width - (horizontalPadding * 2)),
                    e.Item.Height);

                var background = e.Item.Selected
                    ? GetHoverBackgroundColor()
                    : e.ToolStrip?.BackColor ?? System.Drawing.SystemColors.Menu;
                var textColor = e.Item.Enabled
                    ? GetReadableTextColor(background)
                    : System.Drawing.SystemColors.GrayText;

                TextRenderer.DrawText(
                    e.Graphics,
                    e.Text,
                    e.TextFont,
                    rect,
                    textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                return;
            }

            base.OnRenderItemText(e);
        }

        private Color GetHoverBackgroundColor()
        {
            var color = ColorTable.MenuItemSelectedGradientBegin;
            return color.A == 0 ? Color.FromArgb(217, 235, 249) : color;
        }

        private static Color GetReadableTextColor(Color background)
        {
            var luminance = ((0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B)) / 255.0;
            return luminance < 0.5 ? Color.White : Color.FromArgb(31, 31, 31);
        }
    }

    private static Font CreateMenuFont()
    {
        var familyName = System.Drawing.SystemFonts.MenuFont?.FontFamily.Name;
        return new Font(
            string.IsNullOrWhiteSpace(familyName) ? "Segoe UI" : familyName,
            9.5f,
            System.Drawing.FontStyle.Regular,
            GraphicsUnit.Point);
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/TaskbarFolders;component/Resources/app.ico", UriKind.Absolute));
            if (streamInfo?.Stream is null)
            {
                return null;
            }

            using var stream = streamInfo.Stream;
            return new Icon(stream);
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _menu?.Dispose();
        _menu = null;
        _openItem = null;
        _separator = null;
        _exitItem = null;

        _menuFont?.Dispose();
        _menuFont = null;

        _icon?.Dispose();
        _icon = null;
    }
}
