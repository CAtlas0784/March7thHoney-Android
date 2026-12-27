using System.Globalization;
using March7thHoney.Command;
using March7thHoney.Command.Command;
using March7thHoney.Configuration;
using March7thHoney.Data;
using March7thHoney.Database;
using March7thHoney.Database.Account;
using March7thHoney.Database.Migrations;
using March7thHoney.Database.Quests;
using March7thHoney.Enums;
using March7thHoney.GameServer.Command;
using March7thHoney.GameServer.Server;
using March7thHoney.GameServer.Server.Packet;
using March7thHoney.Internationalization;
using March7thHoney.Kcp;
using March7thHoney.Program.Handbook;
using March7thHoney.Util;
using March7thHoney.WebServer;
using March7thHoney.WebServer.Server;
using March7thHoney.WebServer.Services;

namespace March7thHoney.ServerHost;

public enum ServerRuntimeState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Faulted
}

/// <summary>
///     Shared in-process lifecycle host for March7thHoney across desktop CLI and Android ForegroundService.
/// </summary>
public sealed class March7thServerRuntime
{
    private static readonly Logger Logger = new("Program");

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private bool _logHooked;
    private bool _coreInitialized;
    private bool _gameDataLoaded;
    private ServerRuntimeState _state = ServerRuntimeState.Stopped;

    public DatabaseHelper DatabaseHelper { get; } = new();
    public CommandManager CommandManager { get; } = new();

    public ServerRuntimeState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            OnStateChanged?.Invoke(value);
        }
    }

    public string? LastError { get; private set; }
    public bool HasGameResources { get; private set; }
    public string DispatchUrl => ConfigManager.Config.HttpServer.GetDisplayAddress();
    public string GatewayAddress => ConfigManager.Config.GameServer.GetDisplayAddress();
    public string AdminKey => ConfigManager.Config.MuipServer.AdminKey;

    public event Action<ServerRuntimeState>? OnStateChanged;
    public event Action<string>? OnLogLine;

    public void EnsureLogAttached()
    {
        AdminLogBuffer.Attach();
        if (_logHooked) return;
        _logHooked = true;
        PluginEventCommon.OnLogEntry += HandleLogEntry;
    }

    private void HandleLogEntry(string module, LoggerLevel level, string message)
    {
        if (level == LoggerLevel.DEBUG && !ShowDebugInConsoleSafe()) return;
        var time = DateTime.Now.ToString("HH:mm:ss");
        OnLogLine?.Invoke($"[{time}][{module}][{level}] {message}");
    }

    private static bool ShowDebugInConsoleSafe()
    {
        try { return ConfigManager.Config.ServerOption.LogOption.ShowDebugInConsole; }
        catch { return false; }
    }

    public async Task<bool> StartAsync(string workingDirectory, bool allowMissingResources = false,
        bool upgradeDatabase = false, CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (State is ServerRuntimeState.Running or ServerRuntimeState.Starting)
                return State == ServerRuntimeState.Running;

            LastError = null;
            State = ServerRuntimeState.Starting;

            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                Directory.CreateDirectory(workingDirectory);
                Directory.SetCurrentDirectory(workingDirectory);
            }

            EnsureLogAttached();
            var startTime = DateTime.Now;

            try
            {
                ConfigManager.LoadConfig();
            }
            catch (Exception e)
            {
                TryOpenLogFiles();
                LastError = e.Message;
                Logger.Error(
                    I18NManager.Translate("Server.ServerInfo.FailedToLoadItem", I18NManager.Translate("Word.Config")), e);
                State = ServerRuntimeState.Faulted;
                return false;
            }

            if (!TryOpenLogFiles())
            {
                LastError = $"Failed to open the log files in {ConfigManager.Config.Path.LogPath}";
                State = ServerRuntimeState.Faulted;
                return false;
            }

            try
            {
                I18NManager.LoadLanguage();
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Logger.Error(
                    I18NManager.Translate("Server.ServerInfo.FailedToLoadItem", I18NManager.Translate("Word.Language")), e);
                ConfigManager.LogStartupNotices();
                State = ServerRuntimeState.Faulted;
                return false;
            }

            Logger.Info(I18NManager.Translate("Server.ServerInfo.StartingServer"));
            Logger.Info(I18NManager.Translate("Server.ServerInfo.LoadingItem", I18NManager.Translate("Word.Config")));
            Logger.Info(I18NManager.Translate("Server.ServerInfo.LoadingItem", I18NManager.Translate("Word.Language")));
            ConfigManager.Logger.Info(
                I18NManager.Translate("Server.ServerInfo.CurrentVersion", GameConstants.GAME_VERSION));
            ConfigManager.LogStartupNotices();

            Task? databaseInitTask = null;
            if (!DatabaseHelper.LoadAccount)
            {
                try
                {
                    databaseInitTask = Task.Run(DatabaseHelper.Initialize, cancellationToken);
                    while (!DatabaseHelper.LoadAccount)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (databaseInitTask.IsFaulted)
                            databaseInitTask.GetAwaiter().GetResult();
                        await Task.Delay(100, cancellationToken);
                    }

                    Logger.Info(I18NManager.Translate("Server.ServerInfo.LoadedItem",
                        I18NManager.Translate("Word.DatabaseAccount")));
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                    Logger.Error(
                        I18NManager.Translate("Server.ServerInfo.FailedToLoadItem",
                            I18NManager.Translate("Word.Database")), e);
                    State = ServerRuntimeState.Faulted;
                    return false;
                }
            }

            if (ConfigManager.Config.ServerOption.LocalhostMode)
            {
                var local = AccountHelper.EnsureLocalhostAccount();
                Logger.Info($"Localhost auto-login ready: UID {local.Uid} ({local.Username}, role={local.Role})");
            }

            Task? protoDescriptorWarmUp = null;
            if (!_coreInitialized)
            {
                if (!OperatingSystem.IsAndroid())
                    protoDescriptorWarmUp = Task.Run(() => _ = March7thHoney.Proto.StarRailReflection.Descriptor, cancellationToken);
                HandlerManager.Init();
                if (ConfigManager.Config.GameServer.UsePacketEncryption)
                    Crypto.ClientSecretKey = Crypto.InitEc2b();
            }

            Logger.Warn(I18NManager.Translate("Server.ServerInfo.WaitForAllDone"));

            var loadedFromResources = false;
            if (ConfigManager.Config.ServerOption.ServerConfig.RunGateway && !_gameDataLoaded)
            {
                var hasCache = File.Exists(ResourceCache.CachePath);
                var hasRaw = Directory.Exists(ConfigManager.Config.Path.ResourcePath);
                if (!hasCache && !hasRaw && allowMissingResources)
                {
                    HasGameResources = false;
                    Logger.Warn(
                        $"Game data not found ({ResourceCache.CachePath}). Dispatch & Web Console will start, " +
                        "but in-game login requires importing Config/Resource.bin and restarting.");
                }
                else
                {
                    try
                    {
                        loadedFromResources = await GameDataStartup.LoadAsync();
                        _gameDataLoaded = true;
                        HasGameResources = true;
                    }
                    catch (Exception e)
                    {
                        LastError = e.Message;
                        Logger.Error(
                            I18NManager.Translate("Server.ServerInfo.FailedToLoadItem",
                                I18NManager.Translate("Word.GameData")), e);
                        State = ServerRuntimeState.Faulted;
                        return false;
                    }
                }
            }
            else
            {
                HasGameResources = _gameDataLoaded;
            }

            if (!_coreInitialized)
            {
                try
                {
                    CommandManager.RegisterCommands();
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                    Logger.Error(
                        I18NManager.Translate("Server.ServerInfo.FailedToInitializeItem",
                            I18NManager.Translate("Word.Command")), e);
                    State = ServerRuntimeState.Faulted;
                    return false;
                }

                CommandExecutor.OnRunCommand += (sender, e) => { CommandManager.HandleCommand(e, sender); };
                MuipManager.CommandHandler = CommandManager.HandleCommandAsync;
                MuipManager.CommandCatalogProvider = CommandManager.BuildCatalog;
            }

            if (loadedFromResources)
            {
                var handbookThread = new Thread(() => HandbookGenerator.GenerateAll(CommandManager.CommandInfo.Values))
                {
                    IsBackground = true,
                    Name = "HandbookGenerator",
                    Priority = ThreadPriority.Lowest
                };
                handbookThread.Start();
            }

            if (!DatabaseHelper.LoadAllData)
            {
                Logger.Warn(I18NManager.Translate("Server.ServerInfo.WaitForAllDone"));
                try
                {
                    while (!DatabaseHelper.LoadAllData)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (databaseInitTask is { IsFaulted: true })
                            databaseInitTask.GetAwaiter().GetResult();
                        await Task.Delay(100, cancellationToken);
                    }
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                    Logger.Error(
                        I18NManager.Translate("Server.ServerInfo.FailedToLoadItem",
                            I18NManager.Translate("Word.Database")), e);
                    State = ServerRuntimeState.Faulted;
                    return false;
                }

                Logger.Info(I18NManager.Translate("Server.ServerInfo.LoadedItem",
                    I18NManager.Translate("Word.Database")));
            }

            if (!_coreInitialized)
            {
                Logger.Info("Initializing handlers & migrations...");
                AuthRateLimiter.Initialize();
                ServerUtils.InitializeHandlers();
                FormalAvatarMigration.Run(DatabaseHelper);
                CompactQuestData();
                if (upgradeDatabase) DatabaseHelper.UpgradeDatabase();
                if (protoDescriptorWarmUp != null)
                {
                    Logger.Info("Finalizing protocol descriptors...");
                    await protoDescriptorWarmUp;
                }
                March7thHoneyConnection.InitPacketNameMap();
                _coreInitialized = true;
            }

            if (ConfigManager.Config.ServerOption.LocalhostMode)
                AccountHelper.EnsureLocalhostAccount();

            Logger.Info("Starting HTTP dispatch server...");
            await WebProgram.StartAsync([], ConfigManager.Config.HttpServer.Port,
                ConfigManager.Config.HttpServer.GetBindDisplayAddress(), cancellationToken);
            Logger.Info(I18NManager.Translate("Server.ServerInfo.ServerRunning", I18NManager.Translate("Word.Dispatch"),
                ConfigManager.Config.HttpServer.GetDisplayAddress()));

            if (ConfigManager.Config.ServerOption.ServerConfig.RunGateway)
            {
                March7thHoneyListener.CreateConnection = (conversation, remote) => new Connection(conversation, remote);
                March7thHoneyListener.StartListener();
            }

            var elapsed = DateTime.Now - startTime;
            Logger.Info(I18NManager.Translate("Server.ServerInfo.ServerStarted",
                Math.Round(elapsed.TotalSeconds, 2).ToString(CultureInfo.InvariantCulture)));

            if (ConfigManager.Config.ServerOption.EnableMission)
                Logger.Warn(I18NManager.Translate("Server.ServerInfo.MissionEnabled"));

            State = ServerRuntimeState.Running;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Logger.Error($"Server startup failed: {ex.Message}", ex);
            await CleanupRuntimeResourcesAsync();
            State = ServerRuntimeState.Faulted;
            return false;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            if (State == ServerRuntimeState.Stopped) return;
            State = ServerRuntimeState.Stopping;
            await CleanupRuntimeResourcesAsync();
            State = ServerRuntimeState.Stopped;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task CleanupRuntimeResourcesAsync()
    {
        try { March7thHoneyListener.StopListener(); }
        catch (Exception e) { Logger.Error(I18NManager.Translate("Server.Log.StopConnectionsFailed"), e); }

        try { await WebProgram.StopAsync(); }
        catch (Exception e) { Logger.Error($"Failed to stop HTTP server: {e.Message}", e); }

        try
        {
            if (DatabaseHelper.LoadAllData)
                DatabaseHelper.SaveDatabase();
        }
        catch (Exception e)
        {
            Logger.Error($"Failed to save database: {e.Message}", e);
        }
    }

    public void ExecuteCommand(string command)
    {
        var trimmed = (command ?? string.Empty).Trim();
        if (trimmed.StartsWith('/')) trimmed = trimmed[1..].Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        CommandManager.HandleCommand(trimmed, new ConsoleCommandSender(Logger));
    }

    private static bool TryOpenLogFiles()
    {
        try
        {
            LogFiles.RotateAndOpen(ConfigManager.Config.Path.LogPath);
            return true;
        }
        catch (Exception e)
        {
            Logger.Error($"Failed to open the log files in {ConfigManager.Config.Path.LogPath}", e);
            return false;
        }
    }

    private static void CompactQuestData()
    {
        if (!ConfigManager.Config.ServerOption.EnableQuest || QuestDefaults.AutoAcceptedIds.Count == 0) return;

        var online = Listener.GetConnections().Select(c => c.Player?.Uid).OfType<int>().ToHashSet();
        long removed = 0;
        var players = 0;
        foreach (var data in DatabaseHelper.GetAllInstanceFromMap<QuestData>() ?? [])
        {
            if (online.Contains(data.Uid)) continue;
            var count = QuestDefaults.Compact(data);
            if (count == 0) continue;
            removed += count;
            players++;
            DatabaseHelper.MarkDirty(data.Uid);
        }

        if (players > 0)
            Logger.Info(I18NManager.Translate("Server.ServerInfo.CompactedQuests", removed.ToString(), players.ToString()));
    }
}
