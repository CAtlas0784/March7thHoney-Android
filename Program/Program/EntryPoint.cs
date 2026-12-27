using March7thHoney.Command;
using March7thHoney.Command.Command;
using March7thHoney.Configuration;
using March7thHoney.Database;
using March7thHoney.GameServer.Command;
using March7thHoney.Internationalization;
using March7thHoney.ServerHost;
using March7thHoney.Util;
using System.Runtime.InteropServices;

namespace March7thHoney.Program.Program;

public class EntryPoint
{
    private static readonly Logger Logger = new("Program");
    public static readonly March7thServerRuntime Runtime = new();
    public static DatabaseHelper DatabaseHelper => Runtime.DatabaseHelper;
    public static CommandManager CommandManager => Runtime.CommandManager;
    private static PosixSignalRegistration? _sigtermRegistration;

    private const int StartupFailedExitCode = 1;
    private static int _cleanupStarted;

    public static async Task<int> Main(string[] args)
    {
        ServerConsole.InitConsole();
        ServerConsole.RedrawInput(ServerConsole.Input);
        // Capture log output from the very first line so the admin console's log viewer has the boot history.
        Runtime.EnsureLogAttached();

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            Logger.Info(I18NManager.Translate("Server.ServerInfo.Shutdown"));
            PerformCleanup();
        };
        AppDomain.CurrentDomain.UnhandledException += (obj, arg) =>
        {
            Logger.Error(I18NManager.Translate("Server.ServerInfo.UnhandledException", obj.GetType().Name),
                (Exception)arg.ExceptionObject);
            Logger.Info(I18NManager.Translate("Server.ServerInfo.Shutdown"));
            PerformCleanup();
            Environment.Exit(1);
        };

        Console.CancelKeyPress += (_, eventArgs) =>
        {
            Logger.Info(I18NManager.Translate("Server.ServerInfo.CancelKeyPressed"));
            eventArgs.Cancel = true;
            Environment.Exit(0);
        };
        // .NET 10 dropped ProcessExit on window-close/logoff/shutdown; hook the Win32 console control events so the DB save runs (Windows-only kernel32 P/Invoke).
        if (OperatingSystem.IsWindows())
            SetConsoleCtrlHandler(ConsoleCtrlHandlerKeepAlive, true);
        else if (OperatingSystem.IsLinux())
            _sigtermRegistration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSigTerm);

        var started = await Runtime.StartAsync(
            Directory.GetCurrentDirectory(),
            allowMissingResources: false,
            upgradeDatabase: args.Contains("--upgrade-database"));

        if (!started)
        {
            WaitForEnterIfInteractive();
            return StartupFailedExitCode;
        }

        await LifecycleNotifier.NotifyStartedAsync(GameConstants.GAME_VERSION);

        ServerConsole.OnConsoleExecuteCommand += command =>
        {
            Runtime.ExecuteCommand(command);
            ServerConsole.RedrawInput(ServerConsole.Input);
        };

        ServerConsole.ListenConsole();
        GC.KeepAlive(_sigtermRegistration);
        return 0;
    }

    private static void WaitForEnterIfInteractive()
    {
        if (Console.IsInputRedirected || !Environment.UserInteractive) return;
        Console.ReadLine();
    }

    public static ConfigContainer GetConfig()
    {
        return ConfigManager.Config;
    }

    private delegate bool ConsoleCtrlHandlerRoutine(uint ctrlType);

    private static readonly ConsoleCtrlHandlerRoutine ConsoleCtrlHandlerKeepAlive = OnConsoleCtrl;

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandlerRoutine handler, bool add);

    private static bool OnConsoleCtrl(uint ctrlType)
    {
        if (ctrlType is 2 or 5 or 6) Environment.Exit(0);
        return false;
    }

    private static void OnSigTerm(PosixSignalContext context)
    {
        context.Cancel = true;
        Environment.Exit(0);
    }

    private static void PerformCleanup()
    {
        if (Interlocked.Exchange(ref _cleanupStarted, 1) != 0) return;
        var notificationTask = LifecycleNotifier.NotifyMaintenanceAsync();
        Runtime.StopAsync().GetAwaiter().GetResult();
        notificationTask.GetAwaiter().GetResult();
    }
}
