using System.Windows;
using Mark.TaskbarFolders.Helpers;
using Mark.TaskbarFolders.Resources;
using Mark.TaskbarFolders.ViewModels;
using Mark.TaskbarFolders.Views;
using Microsoft.Extensions.Logging;

namespace Mark.TaskbarFolders.Services;

public sealed class FlyoutLauncher : IDisposable
{
    private const int DebounceMilliseconds = 200;
    internal const int DeactivateToggleSuppressionMs = 600;
    private static readonly TimeSpan PostCloseTrimDelay = TimeSpan.FromSeconds(15);

    private readonly StaExecutor? _ownedSta;
    private readonly LoggerFactory? _ownedLoggerFactory;
    private readonly ConfigService _config;
    private readonly IconService _icon;
    private readonly LaunchService _launch;
    private readonly ThemeService _theme;
    private readonly TaskbarGeometryService _geometry;
    private readonly ILoggerFactory _loggerFactory;
    private readonly MemoryTrimService? _memoryTrim;
    private readonly Action<string>? _onDeactivatedClose;

    private Window? _currentWindow;
    private string? _currentGroupId;
    private string? _lastDeactivatedGroupId;
    private long _lastDeactivatedAt;
    private long _shownAt;
    private bool _disposed;

    public FlyoutLauncher(Action<string>? onDeactivatedClose = null)
    {
        var sta = new StaExecutor();
        var loggerFactory = new LoggerFactory();
        loggerFactory.AddProvider(new FileLoggerProvider(AppPaths.LogFile));

        _ownedSta = sta;
        _ownedLoggerFactory = loggerFactory;
        _loggerFactory = loggerFactory;
        _onDeactivatedClose = onDeactivatedClose;
        _config = new ConfigService(logger: loggerFactory.CreateLogger<ConfigService>());
        _icon = new IconService(sta, loggerFactory.CreateLogger<IconService>());
        _launch = new LaunchService(loggerFactory.CreateLogger<LaunchService>());
        _theme = new ThemeService();
        _geometry = new TaskbarGeometryService(loggerFactory.CreateLogger<TaskbarGeometryService>());
    }

    private FlyoutLauncher(
        ConfigService config,
        IconService icon,
        LaunchService launch,
        ThemeService theme,
        TaskbarGeometryService geometry,
        ILoggerFactory loggerFactory,
        MemoryTrimService? memoryTrim)
    {
        _config = config;
        _icon = icon;
        _launch = launch;
        _theme = theme;
        _geometry = geometry;
        _loggerFactory = loggerFactory;
        _memoryTrim = memoryTrim;
    }

    public static FlyoutLauncher CreateForHost(
        ConfigService config,
        IconService icon,
        LaunchService launch,
        ThemeService theme,
        TaskbarGeometryService geometry,
        ILoggerFactory loggerFactory,
        MemoryTrimService? memoryTrim = null) =>
        new(config, icon, launch, theme, geometry, loggerFactory, memoryTrim);

    public bool Show(string groupId, bool showErrorDialog = true, bool applyTheme = true)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            return dispatcher.Invoke(() => Show(groupId, showErrorDialog, applyTheme));
        }

        _memoryTrim?.CancelPendingTrim();

        var settings = _config.Load();
        StartupProfiler.Mark("FlyoutConfigLoaded");
        var group = settings.Groups.FirstOrDefault(
            candidate => candidate.Id.Equals(groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            if (showErrorDialog)
            {
                MessageBox.Show(
                    Strings.Format("ErrorGroupMissing", groupId),
                    Strings.Get("ErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            return false;
        }

        if (_currentWindow is not null)
        {
            var sameGroup = string.Equals(_currentGroupId, group.Id, StringComparison.OrdinalIgnoreCase);
            if (sameGroup)
            {
                if (Environment.TickCount64 - _shownAt < DebounceMilliseconds)
                {
                    _currentWindow.Activate();
                    return true;
                }

                ClearDeactivatedClose();
                CloseCurrent();
                return true;
            }

            CloseCurrent();
        }
        else if (ShouldSuppressReopenAfterDeactivate(group.Id, Environment.TickCount64))
        {
            ClearDeactivatedClose();
            return true;
        }

        ClearDeactivatedClose();

        if (applyTheme)
        {
            _theme.Apply(settings.Theme);
        }

        var viewModel = new FlyoutViewModel(
            group,
            _config,
            _launch,
            _icon,
            _loggerFactory.CreateLogger<FlyoutViewModel>());

        var window = new FlyoutWindow(viewModel, _geometry);
        _theme.ApplyGroupTheme(window, group.ThemeColor);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_currentWindow, window))
            {
                _currentWindow = null;
                _currentGroupId = null;
            }

            if (window.ClosedByDeactivation)
            {
                RecordDeactivatedClose(group.Id, Environment.TickCount64);
                _onDeactivatedClose?.Invoke(group.Id);
            }

            _memoryTrim?.ScheduleTrim(PostCloseTrimDelay);
        };

        _currentWindow = window;
        _currentGroupId = group.Id;
        window.Show();
        _shownAt = Environment.TickCount64;
        StartupProfiler.Mark("FlyoutWindowShown");
        _ = viewModel.LoadIconsAsync();
        return true;
    }

    public void CloseCurrent()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(CloseCurrent);
            return;
        }

        var window = _currentWindow;
        _currentWindow = null;
        _currentGroupId = null;
        if (window is not null)
        {
            window.Close();
        }
    }

    internal void RecordDeactivatedClose(string groupId, long nowTickCount)
    {
        _lastDeactivatedGroupId = groupId;
        _lastDeactivatedAt = nowTickCount;
    }

    internal bool ShouldSuppressReopenAfterDeactivate(string groupId, long nowTickCount)
    {
        if (_lastDeactivatedGroupId is null)
        {
            return false;
        }

        if (!string.Equals(_lastDeactivatedGroupId, groupId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var elapsed = nowTickCount - _lastDeactivatedAt;
        return elapsed >= 0 && elapsed < DeactivateToggleSuppressionMs;
    }

    internal void ClearDeactivatedClose()
    {
        _lastDeactivatedGroupId = null;
        _lastDeactivatedAt = 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseCurrent();
        _ownedSta?.Dispose();
        _ownedLoggerFactory?.Dispose();
    }
}
