using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using March7thHoney.AndroidApp.Services;
using March7thHoney.ServerHost;

namespace March7thHoney.AndroidApp;

[Activity(
    Label = "March7thHoney 5.0 Beta",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public sealed class MainActivity : Activity
{
    private const int RequestImportResource = 7001;
    private const int RequestPostNotifications = 7002;

    private static readonly Color BgColor = Color.ParseColor("#0F1219");
    private static readonly Color SurfaceColor = Color.ParseColor("#181C27");
    private static readonly Color SurfaceAltColor = Color.ParseColor("#202636");
    private static readonly Color BorderColor = Color.ParseColor("#2B3348");
    private static readonly Color AccentCyan = Color.ParseColor("#54C3F7");
    private static readonly Color AccentPink = Color.ParseColor("#EB6F92");
    private static readonly Color GreenColor = Color.ParseColor("#4FD18B");
    private static readonly Color AmberColor = Color.ParseColor("#F6C177");
    private static readonly Color TextPrimary = Color.ParseColor("#EEF2F8");
    private static readonly Color TextSecondary = Color.ParseColor("#97A3B8");

    private string? _workDir;
    private bool _autoScroll = true;
    private bool _importingResource;
    private int _activeTab;
    private string _currentWebPath = "/player/index.html";

    // Header
    private TextView _statusBadge = null!;

    // Tab containers & nav buttons
    private View _serverView = null!;
    private View _consoleView = null!;
    private View _webViewContainer = null!;
    private Button[] _tabButtons = null!;

    // Server tab controls
    private TextView _dispatchInfoText = null!;
    private TextView _gatewayInfoText = null!;
    private TextView _resourceStatusText = null!;
    private TextView _adminKeyText = null!;
    private TextView _errorBannerText = null!;
    private Button _startStopButton = null!;
    private Button _importResourceButton = null!;
    private Button _downloadResourceButton = null!;
    private EditText _resourceUrlInput = null!;
    private Switch _lanSwitch = null!;

    // Console tab controls
    private ScrollView _logScrollView = null!;
    private TextView _logTextView = null!;
    private EditText _commandInput = null!;
    private CheckBox _autoScrollCheck = null!;

    // Web tab controls
    private Android.Webkit.WebView _webView = null!;
    private TextView _webHintText = null!;
    private Button _playerTabBtn = null!;
    private Button _adminTabBtn = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
#pragma warning disable CA1422
            Window?.SetStatusBarColor(BgColor);
            Window?.SetNavigationBarColor(SurfaceColor);
#pragma warning restore CA1422
        }

        BuildUi();
        RequestNotificationPermissionIfNeeded();
        _ = InitializeWorkspaceAsync();
    }

    protected override void OnStart()
    {
        base.OnStart();
        ServerForegroundService.OnStateChanged += HandleStateChanged;
        ServerForegroundService.OnLogAdded += HandleLogAdded;
        ServerForegroundService.OnResourceStatusChanged += HandleResourceStatusChanged;
        RefreshLogView();
        UpdateUiForState(ServerForegroundService.CurrentState);
    }

    protected override void OnStop()
    {
        ServerForegroundService.OnStateChanged -= HandleStateChanged;
        ServerForegroundService.OnLogAdded -= HandleLogAdded;
        ServerForegroundService.OnResourceStatusChanged -= HandleResourceStatusChanged;
        base.OnStop();
    }

    private async Task InitializeWorkspaceAsync()
    {
        try
        {
            _workDir = await AssetBootstrapper.EnsureConfigExtractedAsync(this);
            try
            {
                await AssetBootstrapper.TryAutoDetectLocalResourceBinAsync(this, _workDir);
            }
            catch
            {
                // Non-fatal; user can still supply URL or pick Resource.bin manually.
            }
            RunOnUiThread(() =>
            {
                RefreshServerMeta();
                UpdateUiForState(ServerForegroundService.CurrentState);
            });
        }
        catch (Exception ex)
        {
            RunOnUiThread(() =>
            {
                _errorBannerText.Text = $"Workspace init error: {ex.Message}";
                _errorBannerText.Visibility = ViewStates.Visible;
            });
        }
    }

    private void RequestNotificationPermissionIfNeeded()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;
        if (CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
            RequestPermissions([Manifest.Permission.PostNotifications], RequestPostNotifications);
    }

    private void BuildUi()
    {
        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        root.SetBackgroundColor(BgColor);
        root.SetFitsSystemWindows(true);

        // Header bar
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        header.SetBackgroundColor(SurfaceColor);
        header.SetPadding(Dp(16), Dp(14), Dp(16), Dp(14));
        header.SetGravity(GravityFlags.CenterVertical);

        var titleStack = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f)
        };
        var title = new TextView(this)
        {
            Text = "March7thHoney 5.0 Beta",
            TextSize = 18f
        };
        title.SetTextColor(TextPrimary);
        title.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);

        var subtitle = new TextView(this)
        {
            Text = "Localhost Server · UID 10001 (GM)",
            TextSize = 12f
        };
        subtitle.SetTextColor(TextSecondary);
        titleStack.AddView(title);
        titleStack.AddView(subtitle);

        _statusBadge = new TextView(this)
        {
            Text = "STOPPED",
            TextSize = 11f
        };
        _statusBadge.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        _statusBadge.SetPadding(Dp(10), Dp(5), Dp(10), Dp(5));
        _statusBadge.Background = MakeRoundedDrawable(SurfaceAltColor, BorderColor, 99);
        _statusBadge.SetTextColor(TextSecondary);

        header.AddView(titleStack);
        header.AddView(_statusBadge);
        root.AddView(header);

        // Content container
        var contentHost = new FrameLayout(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f)
        };

        _serverView = BuildServerTab();
        _consoleView = BuildConsoleTab();
        _webViewContainer = BuildWebPanelTab();

        contentHost.AddView(_serverView);
        contentHost.AddView(_consoleView);
        contentHost.AddView(_webViewContainer);
        root.AddView(contentHost);

        // Bottom tab bar
        var tabBar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        tabBar.SetBackgroundColor(SurfaceColor);
        tabBar.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));

        _tabButtons =
        [
            CreateTabButton("Server", 0),
            CreateTabButton("Console", 1),
            CreateTabButton("Web Panel", 2)
        ];
        foreach (var btn in _tabButtons)
            tabBar.AddView(btn);

        root.AddView(tabBar);
        SetContentView(root);
        SwitchTab(0);
    }

    private View BuildServerTab()
    {
        var scroll = new ScrollView(this)
        {
            LayoutParameters = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        var body = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        body.SetPadding(Dp(16), Dp(16), Dp(16), Dp(24));

        // Error banner
        _errorBannerText = new TextView(this)
        {
            Visibility = ViewStates.Gone,
            TextSize = 13f
        };
        _errorBannerText.SetTextColor(Color.White);
        _errorBannerText.SetPadding(Dp(14), Dp(12), Dp(14), Dp(12));
        _errorBannerText.Background = MakeRoundedDrawable(Color.ParseColor("#4A1E2B"), AccentPink, 12);
        var errLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        errLp.BottomMargin = Dp(12);
        body.AddView(_errorBannerText, errLp);

        // Start/Stop button
        _startStopButton = MakeActionButton("Start Server", AccentCyan, Color.ParseColor("#081018"));
        _startStopButton.Click += (_, _) => OnStartStopClicked();
        var btnLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(52));
        btnLp.BottomMargin = Dp(14);
        body.AddView(_startStopButton, btnLp);

        // Connection card
        var connCard = CreateCard("Endpoints & Localhost Auth");
        _dispatchInfoText = AddCardInfoRow(connCard, "Dispatch HTTP", "http://127.0.0.1:21000");
        _gatewayInfoText = AddCardInfoRow(connCard, "Game KCP UDP", "127.0.0.1:23301");
        AddCardInfoRow(connCard, "Auto-Login", "Any login -> UID 10001 (GM / Developer)");

        var adminRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        adminRow.SetGravity(GravityFlags.CenterVertical);
        adminRow.SetPadding(0, Dp(6), 0, 0);

        var adminCol = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f)
        };
        var adminLabel = new TextView(this) { Text = "Admin Key (/admin)", TextSize = 11f };
        adminLabel.SetTextColor(TextSecondary);
        _adminKeyText = new TextView(this) { Text = "...", TextSize = 12f };
        _adminKeyText.SetTextColor(TextPrimary);
        _adminKeyText.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);
        adminCol.AddView(adminLabel);
        adminCol.AddView(_adminKeyText);

        var copyKeyBtn = MakeSmallButton("Copy");
        copyKeyBtn.Click += (_, _) => CopyToClipboard("AdminKey", _adminKeyText.Text ?? "");
        adminRow.AddView(adminCol);
        adminRow.AddView(copyKeyBtn);
        connCard.AddView(adminRow);
        body.AddView(connCard);

        // Network card
        var netCard = CreateCard("Network Binding");
        var lanRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        lanRow.SetGravity(GravityFlags.CenterVertical);
        var lanTextCol = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f)
        };
        var lanTitle = new TextView(this) { Text = "Allow LAN Connections (0.0.0.0)", TextSize = 14f };
        lanTitle.SetTextColor(TextPrimary);
        var lanSub = new TextView(this) { Text = "Off = Localhost only (127.0.0.1). Restart server after changing.", TextSize = 12f };
        lanSub.SetTextColor(TextSecondary);
        lanTextCol.AddView(lanTitle);
        lanTextCol.AddView(lanSub);

        _lanSwitch = new Switch(this);
        _lanSwitch.CheckedChange += (_, e) => OnLanSwitchChanged(e.IsChecked);
        lanRow.AddView(lanTextCol);
        lanRow.AddView(_lanSwitch);
        netCard.AddView(lanRow);
        body.AddView(netCard);

        // Resource.bin card
        var resCard = CreateCard("Game Data (Resource.bin)");
        _resourceStatusText = new TextView(this) { Text = "Checking...", TextSize = 13f };
        _resourceStatusText.SetTextColor(TextSecondary);
        var resTextLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        resTextLp.BottomMargin = Dp(10);
        resCard.AddView(_resourceStatusText, resTextLp);

        _resourceUrlInput = new EditText(this)
        {
            Hint = "Auto-download URL (optional, saves to Config.json)",
            TextSize = 12.5f
        };
        _resourceUrlInput.SetSingleLine(true);
        _resourceUrlInput.SetTextColor(TextPrimary);
        _resourceUrlInput.SetHintTextColor(TextSecondary);
        _resourceUrlInput.SetPadding(Dp(12), Dp(10), Dp(12), Dp(10));
        _resourceUrlInput.Background = MakeRoundedDrawable(BgColor, BorderColor, 10);
        var urlLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        urlLp.BottomMargin = Dp(10);
        resCard.AddView(_resourceUrlInput, urlLp);

        var resBtnRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };

        _downloadResourceButton = MakeActionButton("Auto-Download", AccentCyan, Color.ParseColor("#081018"));
        _downloadResourceButton.Click += (_, _) => _ = DownloadResourceFromUrlAsync();
        var dlLp = new LinearLayout.LayoutParams(0, Dp(44), 1f);
        dlLp.RightMargin = Dp(8);
        resBtnRow.AddView(_downloadResourceButton, dlLp);

        _importResourceButton = MakeActionButton("Import File", SurfaceAltColor, TextPrimary, BorderColor);
        _importResourceButton.Click += (_, _) => LaunchResourcePicker();
        resBtnRow.AddView(_importResourceButton, new LinearLayout.LayoutParams(0, Dp(44), 1f));
        resCard.AddView(resBtnRow);
        body.AddView(resCard);

        // Client guide card
        var guideCard = CreateCard("How to Connect");
        var guideText = new TextView(this)
        {
            Text = "1. Set Resource.bin URL, place Resource.bin in Downloads, or tap Import File.\n" +
                   "2. Tap Start Server (auto-fetches Resource.bin if missing).\n" +
                   "3. Point your HSR 5.0 Beta (4.8.51) Android client proxy/patch to 127.0.0.1:21000.\n" +
                   "4. Type any username & password in-game — auto-logs into UID 10001 (GM).",
            TextSize = 12.5f
        };
        guideText.SetTextColor(TextSecondary);
        guideText.SetLineSpacing(Dp(3), 1f);
        guideCard.AddView(guideText);
        body.AddView(guideCard);

        scroll.AddView(body);
        return scroll;
    }

    private View BuildConsoleTab()
    {
        var layout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        layout.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));

        // Toolbar
        var bar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        bar.SetGravity(GravityFlags.CenterVertical);

        _autoScrollCheck = new CheckBox(this) { Text = "Auto-scroll", Checked = true };
        _autoScrollCheck.SetTextColor(TextSecondary);
        _autoScrollCheck.CheckedChange += (_, e) => _autoScroll = e.IsChecked;
        bar.AddView(_autoScrollCheck, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

        var clearBtn = MakeSmallButton("Clear");
        clearBtn.Click += (_, _) =>
        {
            ServerForegroundService.ClearLogs();
            _logTextView.Text = string.Empty;
        };
        bar.AddView(clearBtn);
        layout.AddView(bar);

        // Log output
        _logScrollView = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f)
        };
        _logScrollView.Background = MakeRoundedDrawable(Color.ParseColor("#0A0C12"), BorderColor, 10);
        _logScrollView.SetPadding(Dp(10), Dp(10), Dp(10), Dp(10));

        _logTextView = new TextView(this)
        {
            TextSize = 11f,
            Text = ""
        };
        _logTextView.SetTextColor(Color.ParseColor("#D4DCEB"));
        _logTextView.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);
        _logTextView.SetTextIsSelectable(true);
        _logScrollView.AddView(_logTextView);
        var logLp = (LinearLayout.LayoutParams)_logScrollView.LayoutParameters!;
        logLp.TopMargin = Dp(8);
        logLp.BottomMargin = Dp(8);
        layout.AddView(_logScrollView);

        // Quick command chips
        var chipScroll = new HorizontalScrollView(this)
        {
            HorizontalScrollBarEnabled = false,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        var chipRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var cmd in new[] { "help", "scene reload", "giveall", "unstuck" })
        {
            var cBtn = MakeSmallButton(cmd);
            var chipLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            chipLp.RightMargin = Dp(6);
            cBtn.Click += (_, _) =>
            {
                _commandInput.Text = cmd;
                _commandInput.SetSelection(cmd.Length);
            };
            chipRow.AddView(cBtn, chipLp);
        }
        chipScroll.AddView(chipRow);
        var chipScrollLp = (LinearLayout.LayoutParams)chipScroll.LayoutParameters!;
        chipScrollLp.BottomMargin = Dp(8);
        layout.AddView(chipScroll);

        // Input row
        var inputRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        inputRow.SetGravity(GravityFlags.CenterVertical);

        _commandInput = new EditText(this)
        {
            Hint = "Command (e.g. give 101 10 or scene reload)",
            TextSize = 13f
        };
        _commandInput.SetSingleLine(true);
        _commandInput.SetTextColor(TextPrimary);
        _commandInput.SetHintTextColor(TextSecondary);
        _commandInput.SetPadding(Dp(12), Dp(10), Dp(12), Dp(10));
        _commandInput.Background = MakeRoundedDrawable(SurfaceColor, BorderColor, 10);
        _commandInput.ImeOptions = Android.Views.InputMethods.ImeAction.Send;
        _commandInput.EditorAction += (_, e) =>
        {
            if (e.ActionId == Android.Views.InputMethods.ImeAction.Send)
                SendConsoleCommand();
        };
        var inputLp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
        inputLp.RightMargin = Dp(8);
        inputRow.AddView(_commandInput, inputLp);

        var sendBtn = MakeActionButton("Send", AccentCyan, Color.ParseColor("#081018"));
        sendBtn.Click += (_, _) => SendConsoleCommand();
        inputRow.AddView(sendBtn, new LinearLayout.LayoutParams(Dp(78), Dp(42)));

        layout.AddView(inputRow);
        return layout;
    }

    private View BuildWebPanelTab()
    {
        var layout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };

        var bar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        bar.SetBackgroundColor(SurfaceAltColor);
        bar.SetPadding(Dp(10), Dp(8), Dp(10), Dp(8));

        _playerTabBtn = MakeSmallButton("Player Console");
        _adminTabBtn = MakeSmallButton("Admin Panel");
        var reloadBtn = MakeSmallButton("Reload");
        var browserBtn = MakeSmallButton("Browser");

        _playerTabBtn.Click += (_, _) => LoadWebPath("/player/index.html");
        _adminTabBtn.Click += (_, _) => LoadWebPath("/admin/index.html");
        reloadBtn.Click += (_, _) => LoadWebPath(_currentWebPath);
        browserBtn.Click += (_, _) => OpenCurrentWebInBrowser();

        var spacing = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        spacing.RightMargin = Dp(6);
        bar.AddView(_playerTabBtn, spacing);
        bar.AddView(_adminTabBtn, spacing);
        bar.AddView(reloadBtn, spacing);
        bar.AddView(browserBtn);
        layout.AddView(bar);

        _webHintText = new TextView(this)
        {
            Text = "Start the server on the Server tab to open Player Console or Admin Panel.",
            TextSize = 13f,
            Gravity = GravityFlags.Center
        };
        _webHintText.SetTextColor(TextSecondary);
        _webHintText.SetPadding(Dp(20), Dp(24), Dp(20), Dp(24));
        layout.AddView(_webHintText, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        _webView = new Android.Webkit.WebView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f),
            Visibility = ViewStates.Gone
        };
        _webView.Settings.JavaScriptEnabled = true;
        _webView.Settings.DomStorageEnabled = true;
        _webView.Settings.BuiltInZoomControls = true;
        _webView.Settings.DisplayZoomControls = false;
        _webView.Settings.MixedContentMode = MixedContentHandling.AlwaysAllow;
        _webView.SetWebViewClient(new LocalWebViewClient());
        layout.AddView(_webView);

        return layout;
    }

    private void OnStartStopClicked()
    {
        var state = ServerForegroundService.CurrentState;
        if (state is ServerRuntimeState.Starting or ServerRuntimeState.Stopping) return;

        if (state != ServerRuntimeState.Running && !string.IsNullOrEmpty(_workDir))
        {
            try { AssetBootstrapper.SetResourceDownloadUrl(_workDir, _resourceUrlInput.Text ?? string.Empty); }
            catch { /* non-fatal */ }
        }

        var intent = new Intent(this, typeof(ServerForegroundService));
        if (state == ServerRuntimeState.Running)
        {
            intent.SetAction(ServerForegroundService.ActionStop);
            StartService(intent);
        }
        else
        {
            intent.SetAction(ServerForegroundService.ActionStart);
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                StartForegroundService(intent);
            else
                StartService(intent);
        }
    }

    private void OnLanSwitchChanged(bool isChecked)
    {
        if (string.IsNullOrEmpty(_workDir)) return;
        try
        {
            AssetBootstrapper.SetBindLanEnabled(_workDir, isChecked);
            if (ServerForegroundService.CurrentState == ServerRuntimeState.Running)
                Toast.MakeText(this, "Saved. Restart server to apply bind address.", ToastLength.Short)?.Show();
        }
        catch (Exception ex)
        {
            Toast.MakeText(this, $"Failed to update Config.json: {ex.Message}", ToastLength.Long)?.Show();
        }
    }

    private void LaunchResourcePicker()
    {
        if (_importingResource) return;
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        StartActivityForResult(intent, RequestImportResource);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == RequestImportResource && resultCode == Result.Ok && data?.Data != null)
            _ = ImportSelectedResourceAsync(data.Data);
    }

    private async Task ImportSelectedResourceAsync(Android.Net.Uri uri)
    {
        if (string.IsNullOrEmpty(_workDir))
            _workDir = await AssetBootstrapper.EnsureConfigExtractedAsync(this);

        SetResourceTransferBusy(true, "Copying Resource.bin (0 MB)...");
        try
        {
            long lastReportedMb = -1;
            var totalBytes = await AssetBootstrapper.ImportResourceBinAsync(this, uri, _workDir, copied =>
            {
                var mb = copied / (1024 * 1024);
                if (mb != lastReportedMb)
                {
                    lastReportedMb = mb;
                    RunOnUiThread(() => _resourceStatusText.Text = $"Copying Resource.bin ({mb} MB)...");
                }
            });

            RunOnUiThread(() =>
            {
                RefreshServerMeta();
                Toast.MakeText(this, $"Imported Resource.bin ({totalBytes / (1024 * 1024)} MB). Restart server if running.", ToastLength.Long)?.Show();
            });
        }
        catch (Exception ex)
        {
            RunOnUiThread(() =>
            {
                RefreshServerMeta();
                Toast.MakeText(this, $"Import failed: {ex.Message}", ToastLength.Long)?.Show();
            });
        }
        finally
        {
            SetResourceTransferBusy(false);
        }
    }

    private async Task DownloadResourceFromUrlAsync()
    {
        if (_importingResource) return;
        if (string.IsNullOrEmpty(_workDir))
            _workDir = await AssetBootstrapper.EnsureConfigExtractedAsync(this);

        var url = (_resourceUrlInput.Text ?? string.Empty).Trim();
        AssetBootstrapper.SetResourceDownloadUrl(_workDir, url);

        SetResourceTransferBusy(true, string.IsNullOrEmpty(url)
            ? "Checking local Downloads for Resource.bin..."
            : "Downloading Resource.bin (0 MB)...");

        try
        {
            var foundLocal = await AssetBootstrapper.TryAutoDetectLocalResourceBinAsync(this, _workDir);
            if (!string.IsNullOrEmpty(foundLocal))
            {
                RunOnUiThread(() =>
                {
                    RefreshServerMeta();
                    Toast.MakeText(this, "Imported Resource.bin from local storage.", ToastLength.Short)?.Show();
                });
                return;
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                RunOnUiThread(() =>
                {
                    RefreshServerMeta();
                    Toast.MakeText(this, "Enter a Resource.bin URL or tap Import File.", ToastLength.Short)?.Show();
                });
                return;
            }

            long lastReportedMb = -1;
            var totalBytes = await AssetBootstrapper.DownloadResourceBinAsync(
                url,
                _workDir,
                (copied, total) =>
                {
                    var mb = copied / (1024 * 1024);
                    if (mb != lastReportedMb)
                    {
                        lastReportedMb = mb;
                        var text = total is > 0
                            ? $"Downloading Resource.bin ({mb} / {total.Value / (1024 * 1024)} MB)..."
                            : $"Downloading Resource.bin ({mb} MB)...";
                        RunOnUiThread(() => _resourceStatusText.Text = text);
                    }
                });

            RunOnUiThread(() =>
            {
                RefreshServerMeta();
                Toast.MakeText(this, $"Downloaded Resource.bin ({totalBytes / (1024.0 * 1024.0):F1} MB).", ToastLength.Long)?.Show();
            });
        }
        catch (Exception ex)
        {
            RunOnUiThread(() =>
            {
                RefreshServerMeta();
                Toast.MakeText(this, $"Auto-download failed: {ex.Message}", ToastLength.Long)?.Show();
            });
        }
        finally
        {
            SetResourceTransferBusy(false);
        }
    }

    private void SetResourceTransferBusy(bool busy, string? statusText = null)
    {
        _importingResource = busy;
        RunOnUiThread(() =>
        {
            _importResourceButton.Enabled = !busy;
            _downloadResourceButton.Enabled = !busy;
            _importResourceButton.Text = busy ? "Working..." : "Import File";
            if (!string.IsNullOrEmpty(statusText))
            {
                _resourceStatusText.Text = statusText;
                _resourceStatusText.SetTextColor(AmberColor);
            }
        });
    }

    private void HandleResourceStatusChanged(string status) =>
        RunOnUiThread(() =>
        {
            _resourceStatusText.Text = status;
            _resourceStatusText.SetTextColor(AmberColor);
        });

    private void SendConsoleCommand()
    {
        var cmd = _commandInput.Text?.Trim();
        if (string.IsNullOrWhiteSpace(cmd)) return;

        if (ServerForegroundService.CurrentState != ServerRuntimeState.Running)
        {
            Toast.MakeText(this, "Start the server first.", ToastLength.Short)?.Show();
            return;
        }

        _commandInput.Text = string.Empty;
        ServerForegroundService.ExecuteCommand(cmd);
    }

    private void LoadWebPath(string path)
    {
        _currentWebPath = path;
        UpdateWebPanelButtons();

        if (ServerForegroundService.CurrentState != ServerRuntimeState.Running)
        {
            _webHintText.Visibility = ViewStates.Visible;
            _webView.Visibility = ViewStates.Gone;
            return;
        }

        _webHintText.Visibility = ViewStates.Gone;
        _webView.Visibility = ViewStates.Visible;
        _webView.LoadUrl($"{GetLoopbackWebBase()}{path}");
    }

    private void OpenCurrentWebInBrowser()
    {
        if (ServerForegroundService.CurrentState != ServerRuntimeState.Running)
        {
            Toast.MakeText(this, "Start the server first.", ToastLength.Short)?.Show();
            return;
        }

        var uri = Android.Net.Uri.Parse($"{GetLoopbackWebBase()}{_currentWebPath}");
        StartActivity(new Intent(Intent.ActionView, uri));
    }

    private string GetLoopbackWebBase()
    {
        var port = 21000;
        if (!string.IsNullOrEmpty(_workDir))
        {
            try { port = AssetBootstrapper.LoadOrCreateConfig(_workDir).HttpServer.Port; }
            catch { /* default 21000 */ }
        }
        return $"http://127.0.0.1:{port}";
    }

    private void UpdateWebPanelButtons()
    {
        var isPlayer = _currentWebPath.StartsWith("/player", StringComparison.Ordinal);
        _playerTabBtn.Background = MakeRoundedDrawable(isPlayer ? AccentCyan : SurfaceColor, BorderColor, 8);
        _playerTabBtn.SetTextColor(isPlayer ? Color.ParseColor("#081018") : TextPrimary);
        _adminTabBtn.Background = MakeRoundedDrawable(!isPlayer ? AccentCyan : SurfaceColor, BorderColor, 8);
        _adminTabBtn.SetTextColor(!isPlayer ? Color.ParseColor("#081018") : TextPrimary);
    }

    private void SwitchTab(int index)
    {
        _activeTab = index;
        _serverView.Visibility = index == 0 ? ViewStates.Visible : ViewStates.Gone;
        _consoleView.Visibility = index == 1 ? ViewStates.Visible : ViewStates.Gone;
        _webViewContainer.Visibility = index == 2 ? ViewStates.Visible : ViewStates.Gone;

        for (var i = 0; i < _tabButtons.Length; i++)
        {
            var selected = i == index;
            _tabButtons[i].SetTextColor(selected ? AccentCyan : TextSecondary);
            _tabButtons[i].Background = MakeRoundedDrawable(selected ? SurfaceAltColor : SurfaceColor, selected ? AccentCyan : Color.Transparent, 10);
        }

        if (index == 2 && ServerForegroundService.CurrentState == ServerRuntimeState.Running && _webView.Url == null)
            LoadWebPath(_currentWebPath);
    }

    private void HandleStateChanged(ServerRuntimeState state) =>
        RunOnUiThread(() => UpdateUiForState(state));

    private void HandleLogAdded(string line) =>
        RunOnUiThread(() =>
        {
            var current = _logTextView.Text ?? string.Empty;
            var updated = string.IsNullOrEmpty(current) ? line : $"{current}\n{line}";
            if (updated.Length > 80_000)
                updated = updated[^60_000..];
            _logTextView.Text = updated;
            if (_autoScroll)
                _logScrollView.Post(() => _logScrollView.FullScroll(FocusSearchDirection.Down));
        });

    private void RefreshLogView()
    {
        var lines = ServerForegroundService.GetLogSnapshot();
        _logTextView.Text = string.Join('\n', lines);
        if (_autoScroll)
            _logScrollView.Post(() => _logScrollView.FullScroll(FocusSearchDirection.Down));
    }

    private void RefreshServerMeta()
    {
        if (string.IsNullOrEmpty(_workDir)) return;

        var cfg = AssetBootstrapper.LoadOrCreateConfig(_workDir);
        _dispatchInfoText.Text = cfg.HttpServer.GetDisplayAddress();
        _gatewayInfoText.Text = cfg.GameServer.GetDisplayAddress();
        _adminKeyText.Text = cfg.MuipServer.AdminKey;

        var lan = string.Equals(cfg.HttpServer.BindAddress, "0.0.0.0", StringComparison.Ordinal);
        if (_lanSwitch.Checked != lan)
            _lanSwitch.Checked = lan;

        if (!_resourceUrlInput.HasFocus &&
            !string.Equals(_resourceUrlInput.Text ?? string.Empty, cfg.Path.ResourceDownloadUrl ?? string.Empty, StringComparison.Ordinal))
        {
            _resourceUrlInput.Text = cfg.Path.ResourceDownloadUrl ?? string.Empty;
        }

        var (exists, sizeBytes) = AssetBootstrapper.GetResourceBinInfo(_workDir);
        if (exists)
        {
            var mb = sizeBytes / (1024.0 * 1024.0);
            _resourceStatusText.Text = $"Ready · {mb:F1} MB (Config/Resource.bin)";
            _resourceStatusText.SetTextColor(GreenColor);
        }
        else
        {
            _resourceStatusText.Text = "Missing · Add URL, put in Downloads, or tap Import File.";
            _resourceStatusText.SetTextColor(AmberColor);
        }
    }

    private void UpdateUiForState(ServerRuntimeState state)
    {
        RefreshServerMeta();

        var (badgeText, badgeColor) = state switch
        {
            ServerRuntimeState.Starting => ("STARTING", AmberColor),
            ServerRuntimeState.Running => ("RUNNING", GreenColor),
            ServerRuntimeState.Stopping => ("STOPPING", AmberColor),
            ServerRuntimeState.Faulted => ("FAULTED", AccentPink),
            _ => ("STOPPED", TextSecondary)
        };
        _statusBadge.Text = badgeText;
        _statusBadge.SetTextColor(badgeColor);

        switch (state)
        {
            case ServerRuntimeState.Starting:
                _startStopButton.Text = "Starting...";
                _startStopButton.Enabled = false;
                _startStopButton.Background = MakeRoundedDrawable(SurfaceAltColor, BorderColor, 12);
                _startStopButton.SetTextColor(TextSecondary);
                break;
            case ServerRuntimeState.Running:
                _startStopButton.Text = "Stop Server";
                _startStopButton.Enabled = true;
                _startStopButton.Background = MakeRoundedDrawable(AccentPink, AccentPink, 12);
                _startStopButton.SetTextColor(Color.White);
                _dispatchInfoText.Text = ServerForegroundService.DispatchUrl;
                _gatewayInfoText.Text = ServerForegroundService.GatewayAddress;
                _adminKeyText.Text = ServerForegroundService.AdminKey;
                if (_activeTab == 2 && _webView.Url == null)
                    LoadWebPath(_currentWebPath);
                break;
            case ServerRuntimeState.Stopping:
                _startStopButton.Text = "Stopping...";
                _startStopButton.Enabled = false;
                _startStopButton.Background = MakeRoundedDrawable(SurfaceAltColor, BorderColor, 12);
                _startStopButton.SetTextColor(TextSecondary);
                break;
            default:
                _startStopButton.Text = "Start Server";
                _startStopButton.Enabled = true;
                _startStopButton.Background = MakeRoundedDrawable(AccentCyan, AccentCyan, 12);
                _startStopButton.SetTextColor(Color.ParseColor("#081018"));
                break;
        }

        if (state == ServerRuntimeState.Faulted && !string.IsNullOrWhiteSpace(ServerForegroundService.CurrentError))
        {
            _errorBannerText.Text = ServerForegroundService.CurrentError;
            _errorBannerText.Visibility = ViewStates.Visible;
        }
        else if (state != ServerRuntimeState.Stopped)
        {
            _errorBannerText.Visibility = ViewStates.Gone;
        }
    }

    private LinearLayout CreateCard(string title)
    {
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        ((LinearLayout.LayoutParams)card.LayoutParameters!).BottomMargin = Dp(12);
        card.SetPadding(Dp(14), Dp(14), Dp(14), Dp(14));
        card.Background = MakeRoundedDrawable(SurfaceColor, BorderColor, 14);

        var titleView = new TextView(this)
        {
            Text = title,
            TextSize = 14f
        };
        titleView.SetTextColor(AccentCyan);
        titleView.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        lp.BottomMargin = Dp(8);
        card.AddView(titleView, lp);
        return card;
    }

    private TextView AddCardInfoRow(LinearLayout card, string label, string value)
    {
        var row = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        row.SetPadding(0, Dp(4), 0, Dp(4));

        var lbl = new TextView(this) { Text = label, TextSize = 12.5f };
        lbl.SetTextColor(TextSecondary);

        var val = new TextView(this) { Text = value, TextSize = 12.5f, Gravity = GravityFlags.End };
        val.SetTextColor(TextPrimary);
        val.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);

        row.AddView(lbl, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        row.AddView(val, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        card.AddView(row);
        return val;
    }

    private Button CreateTabButton(string label, int index)
    {
        var btn = new Button(this)
        {
            Text = label,
            TextSize = 13f,
            LayoutParameters = new LinearLayout.LayoutParams(0, Dp(42), 1f)
        };
        btn.SetAllCaps(false);
        btn.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        btn.Click += (_, _) => SwitchTab(index);
        return btn;
    }

    private Button MakeActionButton(string text, Color bg, Color fg, Color? stroke = null)
    {
        var btn = new Button(this)
        {
            Text = text,
            TextSize = 14f
        };
        btn.SetAllCaps(false);
        btn.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        btn.SetTextColor(fg);
        btn.Background = MakeRoundedDrawable(bg, stroke ?? bg, 12);
        return btn;
    }

    private Button MakeSmallButton(string text)
    {
        var btn = new Button(this)
        {
            Text = text,
            TextSize = 12f
        };
        btn.SetAllCaps(false);
        btn.SetTextColor(TextPrimary);
        btn.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        btn.SetMinimumWidth(0);
        btn.SetMinimumHeight(0);
        btn.Background = MakeRoundedDrawable(SurfaceAltColor, BorderColor, 8);
        return btn;
    }

    private void CopyToClipboard(string label, string text)
    {
        var cm = GetSystemService(ClipboardService) as Android.Content.ClipboardManager;
        if (cm != null)
        {
            cm.PrimaryClip = ClipData.NewPlainText(label, text);
            Toast.MakeText(this, $"{label} copied", ToastLength.Short)?.Show();
        }
    }

    private GradientDrawable MakeRoundedDrawable(Color fill, Color stroke, int radiusDp)
    {
        var drawable = new GradientDrawable();
        drawable.SetColor(fill);
        drawable.SetCornerRadius(Dp(radiusDp));
        drawable.SetStroke(Dp(1), stroke);
        return drawable;
    }

    private int Dp(int dp) =>
        (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, dp, Resources?.DisplayMetrics);

    private sealed class LocalWebViewClient : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(Android.Webkit.WebView? view, IWebResourceRequest? request) => false;
    }
}
