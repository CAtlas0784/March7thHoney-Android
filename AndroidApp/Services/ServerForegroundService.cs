using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using March7thHoney.ServerHost;

namespace March7thHoney.AndroidApp.Services;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeDataSync)]
public sealed class ServerForegroundService : Service
{
    public const string ActionStart = "dev.march7th.honey.android.action.START";
    public const string ActionStop = "dev.march7th.honey.android.action.STOP";
    public const string ActionExecCommand = "dev.march7th.honey.android.action.EXEC";
    public const string ExtraCommand = "command";

    private const string ChannelId = "march7th_server_channel";
    private const int NotificationId = 4701;
    private const int MaxLogLines = 1000;

    private static readonly object LogLock = new();
    private static readonly Queue<string> LogLines = new();
    private static readonly March7thServerRuntime Runtime = new();
    private static bool _runtimeWired;

    private PowerManager.WakeLock? _wakeLock;

    public static ServerRuntimeState CurrentState => Runtime.State;
    public static string? CurrentError => Runtime.LastError;
    public static bool HasGameResources => Runtime.HasGameResources;
    public static string DispatchUrl => Runtime.DispatchUrl;
    public static string GatewayAddress => Runtime.GatewayAddress;
    public static string AdminKey => Runtime.AdminKey;

    public static event Action<ServerRuntimeState>? OnStateChanged;
    public static event Action<string>? OnLogAdded;
    public static event Action<string>? OnResourceStatusChanged;

    static ServerForegroundService()
    {
        EnsureRuntimeWired();
    }

    private static void EnsureRuntimeWired()
    {
        if (_runtimeWired) return;
        _runtimeWired = true;
        Runtime.EnsureLogAttached();
        Runtime.OnLogLine += line =>
        {
            lock (LogLock)
            {
                if (LogLines.Count >= MaxLogLines)
                    LogLines.Dequeue();
                LogLines.Enqueue(line);
            }
            OnLogAdded?.Invoke(line);
        };
        Runtime.OnStateChanged += state => OnStateChanged?.Invoke(state);
    }

    public static string[] GetLogSnapshot()
    {
        lock (LogLock)
            return [.. LogLines];
    }

    public static void ClearLogs()
    {
        lock (LogLock)
            LogLines.Clear();
    }

    public static void ExecuteCommand(string command)
    {
        if (Runtime.State != ServerRuntimeState.Running) return;
        _ = Task.Run(() =>
        {
            try { Runtime.ExecuteCommand(command); }
            catch (Exception ex) { AppendSystemLog($"Command failed: {ex.Message}"); }
        });
    }

    private static void AppendSystemLog(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}][Android][INFO] {message}";
        lock (LogLock)
        {
            if (LogLines.Count >= MaxLogLines)
                LogLines.Dequeue();
            LogLines.Enqueue(line);
        }
        OnLogAdded?.Invoke(line);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        EnsureNotificationChannel();
        EnsureRuntimeWired();
        Runtime.OnStateChanged += HandleServiceStateChanged;
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var action = intent?.Action ?? ActionStart;
        switch (action)
        {
            case ActionStop:
                _ = StopServerAsync();
                return StartCommandResult.NotSticky;

            case ActionExecCommand:
                var cmd = intent?.GetStringExtra(ExtraCommand);
                if (!string.IsNullOrWhiteSpace(cmd))
                    ExecuteCommand(cmd);
                return StartCommandResult.Sticky;

            default:
                PromoteToForeground("Starting March7thHoney 5.0 Beta...");
                _ = StartServerAsync();
                return StartCommandResult.Sticky;
        }
    }

    private async Task StartServerAsync()
    {
        if (Runtime.State is ServerRuntimeState.Running or ServerRuntimeState.Starting)
        {
            UpdateNotification(Runtime.State == ServerRuntimeState.Running
                ? $"Running · {Runtime.DispatchUrl}"
                : "Starting March7thHoney 5.0 Beta...");
            return;
        }

        AcquireWakeLock();
        try
        {
            var workDir = await AssetBootstrapper.EnsureConfigExtractedAsync(this);
            AppendSystemLog($"Working directory: {workDir}");
            var (ready, resourceErr) = await AssetBootstrapper.TryAutoAcquireResourceBinAsync(
                this,
                workDir,
                status =>
                {
                    AppendSystemLog(status);
                    UpdateNotification(status);
                    OnResourceStatusChanged?.Invoke(status);
                });
            if (!ready && !string.IsNullOrWhiteSpace(resourceErr))
                AppendSystemLog($"Resource.bin auto-download failed: {resourceErr}");

            var ok = await Runtime.StartAsync(workDir, allowMissingResources: true);
            if (!ok)
            {
                ReleaseWakeLock();
                StopForegroundCompat();
                StopSelf();
            }
        }
        catch (Exception ex)
        {
            AppendSystemLog($"Fatal startup error: {ex.Message}");
            ReleaseWakeLock();
            StopForegroundCompat();
            StopSelf();
        }
    }

    private async Task StopServerAsync()
    {
        UpdateNotification("Saving database and stopping...");
        await Runtime.StopAsync();
        ReleaseWakeLock();
        StopForegroundCompat();
        StopSelf();
    }

    private void HandleServiceStateChanged(ServerRuntimeState state)
    {
        switch (state)
        {
            case ServerRuntimeState.Starting:
                UpdateNotification("Starting March7thHoney 5.0 Beta...");
                break;
            case ServerRuntimeState.Running:
                var suffix = Runtime.HasGameResources ? "Ready (UID 10001)" : "No Resource.bin (Web/Dispatch only)";
                UpdateNotification($"Running · {Runtime.DispatchUrl} · {suffix}");
                break;
            case ServerRuntimeState.Stopping:
                UpdateNotification("Stopping server...");
                break;
            case ServerRuntimeState.Faulted:
                UpdateNotification($"Faulted: {Runtime.LastError ?? "Unknown error"}");
                break;
        }
    }

    private void PromoteToForeground(string text)
    {
        var notification = BuildNotification(text);
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(NotificationId, notification, ForegroundService.TypeDataSync);
        else
            StartForeground(NotificationId, notification);
    }

    private void UpdateNotification(string text)
    {
        var manager = GetSystemService(NotificationService) as NotificationManager;
        manager?.Notify(NotificationId, BuildNotification(text));
    }

    private void StopForegroundCompat()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(24))
            StopForeground(StopForegroundFlags.Remove);
        else
            #pragma warning disable CA1422
            StopForeground(true);
            #pragma warning restore CA1422
    }

    private Notification BuildNotification(string contentText)
    {
        var openIntent = new Intent(this, typeof(MainActivity));
        openIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var openPending = PendingIntent.GetActivity(
            this, 0, openIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var stopIntent = new Intent(this, typeof(ServerForegroundService));
        stopIntent.SetAction(ActionStop);
        var stopPending = PendingIntent.GetService(
            this, 1, stopIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var builder = new Notification.Builder(this, ChannelId)
            .SetContentTitle("March7thHoney 5.0 Beta (4.8.51)")
            .SetContentText(contentText)
            .SetSmallIcon(Resource.Drawable.ic_stat_server)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetContentIntent(openPending)
            .AddAction(new Notification.Action.Builder(null, "Stop", stopPending).Build());

        return builder.Build();
    }

    private void EnsureNotificationChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        var manager = GetSystemService(NotificationService) as NotificationManager;
        if (manager == null) return;
        if (manager.GetNotificationChannel(ChannelId) != null) return;

        var channel = new NotificationChannel(ChannelId, "March7thHoney Server", NotificationImportance.Low)
        {
            Description = "Keeps the local HSR 5.0 Beta (4.8.51) server running in the background"
        };
        manager.CreateNotificationChannel(channel);
    }

    private void AcquireWakeLock()
    {
        try
        {
            if (_wakeLock is { IsHeld: true }) return;
            var pm = GetSystemService(PowerService) as PowerManager;
            _wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "March7thHoney::ServerWakeLock");
            _wakeLock?.Acquire();
        }
        catch
        {
            // WakeLock failure should never crash the service.
        }
    }

    private void ReleaseWakeLock()
    {
        try
        {
            if (_wakeLock is { IsHeld: true })
                _wakeLock.Release();
            _wakeLock?.Dispose();
            _wakeLock = null;
        }
        catch
        {
            // Ignore release races.
        }
    }

    public override void OnDestroy()
    {
        Runtime.OnStateChanged -= HandleServiceStateChanged;
        if (Runtime.State is ServerRuntimeState.Running or ServerRuntimeState.Starting)
        {
            try { Runtime.StopAsync().GetAwaiter().GetResult(); }
            catch { /* best effort DB flush */ }
        }
        ReleaseWakeLock();
        base.OnDestroy();
    }
}
