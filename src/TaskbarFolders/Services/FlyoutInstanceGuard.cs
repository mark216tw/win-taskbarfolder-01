using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Mark.TaskbarFolders.Services;

public static class FlyoutInstanceGuard
{
    private static readonly object Sync = new();

    private static Mutex? _mutex;
    private static EventWaitHandle? _closeEvent;
    private static RegisteredWaitHandle? _closeWaitHandle;

    public static bool TryAcquire(string groupId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        lock (Sync)
        {
            if (_mutex is not null)
            {
                return true;
            }

            var mutex = new Mutex(initiallyOwned: true, BuildName(groupId), out var createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                return false;
            }

            _mutex = mutex;
            return true;
        }
    }

    public static void RegisterCloseHandler(string groupId, Action onCloseRequested)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(onCloseRequested);

        lock (Sync)
        {
            UnregisterCloseHandlerLocked();

            try
            {
                _closeEvent = new EventWaitHandle(
                    initialState: false,
                    EventResetMode.AutoReset,
                    BuildCloseEventName(groupId));

                _closeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                    _closeEvent,
                    (_, timedOut) =>
                    {
                        if (!timedOut)
                        {
                            onCloseRequested();
                        }
                    },
                    state: null,
                    millisecondsTimeOutInterval: Timeout.Infinite,
                    executeOnlyOnce: false);
            }
            catch
            {
                UnregisterCloseHandlerLocked();
            }
        }
    }

    public static bool TrySignalClose(string groupId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        try
        {
            if (EventWaitHandle.TryOpenExisting(BuildCloseEventName(groupId), out var closeEvent))
            {
                using (closeEvent)
                {
                    return closeEvent.Set();
                }
            }
        }
        catch
        {
            // Signaling an existing flyout instance is best effort.
        }

        return false;
    }

    public static void RecordDeactivatedClose(string groupId, string? directory = null, long? nowUtcTicks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        try
        {
            var path = BuildDeactivatedMarkerPath(groupId, directory);
            var parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            var ticks = nowUtcTicks ?? DateTime.UtcNow.Ticks;
            File.WriteAllText(path, ticks.ToString());
        }
        catch
        {
            // Marker persistence is best effort.
        }
    }

    public static bool ConsumeRecentDeactivatedClose(
        string groupId,
        TimeSpan window,
        string? directory = null,
        long? nowUtcTicks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        try
        {
            var path = BuildDeactivatedMarkerPath(groupId, directory);
            if (!File.Exists(path))
            {
                return false;
            }

            var content = File.ReadAllText(path).Trim();
            File.Delete(path);

            if (!long.TryParse(content, out var recordedTicks))
            {
                return false;
            }

            var elapsedTicks = (nowUtcTicks ?? DateTime.UtcNow.Ticks) - recordedTicks;
            return elapsedTicks >= 0 && elapsedTicks < window.Ticks;
        }
        catch
        {
            return false;
        }
    }

    public static void Release()
    {
        lock (Sync)
        {
            UnregisterCloseHandlerLocked();

            if (_mutex is null)
            {
                return;
            }

            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // The mutex may not be owned if startup failed early.
            }

            _mutex.Dispose();
            _mutex = null;
        }
    }

    private static void UnregisterCloseHandlerLocked()
    {
        _closeWaitHandle?.Unregister(null);
        _closeWaitHandle = null;

        _closeEvent?.Dispose();
        _closeEvent = null;
    }

    internal static string BuildName(string groupId)
    {
        return $@"Local\TaskbarFolders.Flyout.{ComputeHash(groupId)}";
    }

    internal static string BuildCloseEventName(string groupId)
    {
        return $@"Local\TaskbarFolders.Flyout.{ComputeHash(groupId)}.Close";
    }

    internal static string BuildDeactivatedMarkerPath(string groupId, string? directory = null)
    {
        var root = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TaskbarFolders");
        return Path.Combine(root, $"flyout-{ComputeHash(groupId)}.close");
    }

    private static string ComputeHash(string groupId)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(groupId)));
        return hash[..16];
    }
}
