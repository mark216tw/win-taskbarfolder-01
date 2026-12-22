using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using Mark.TaskbarFolders.Resources;

namespace Mark.TaskbarFolders.Services;

public sealed class TrayIconService : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private Icon? _icon;
    private ContextMenuStrip? _menu;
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
        _menu = new ContextMenuStrip();

        var openItem = new ToolStripMenuItem(Strings.Get("TrayOpenEditor"));
        openItem.Click += (_, _) => _onOpenEditor?.Invoke();

        var exitItem = new ToolStripMenuItem(Strings.Get("TrayExit"));
        exitItem.Click += (_, _) => _onExit?.Invoke();

        _menu.Items.Add(openItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Text = Strings.Get("AppTitle"),
            Icon = _icon,
            ContextMenuStrip = _menu,
            Visible = false
        };
        _notifyIcon.DoubleClick += (_, _) => _onOpenEditor?.Invoke();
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

        _icon?.Dispose();
        _icon = null;
    }
}
