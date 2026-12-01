using Cueline.Native;
using Microsoft.Web.WebView2.Core;

namespace Cueline.Strip;

/// <summary>
/// The strip's page in WebView2 (the WKWebView half of StripController.swift). It is hosted as a visual
/// (CoreWebView2CompositionController with DirectComposition), so WebView2 has no window of its own and never gets
/// mouse or keyboard input: the strip window owns all of it. The page is served from the `web` folder next to the
/// exe under a local host name; every navigation and request elsewhere is refused, and the browser's background
/// networking is turned off (NoNetworkArguments).
/// </summary>
sealed class StripWeb : IDisposable
{
    public const string Host = "cueline.example";
    public const string Origin = "https://" + Host + "/";
    public const string PageUrl = Origin + "strip.html";

    /// <summary>Browser arguments that stop WebView2's own background traffic (updates, sync, pings, SmartScreen,
    /// field trials, crash and metrics uploads). The page's requests are blocked separately.</summary>
    public const string NoNetworkArguments =
        "--disable-background-networking --disable-component-update --disable-sync --no-pings " +
        "--disable-domain-reliability --disable-breakpad --metrics-recording-only --no-first-run " +
        "--disable-client-side-phishing-detection --disable-default-apps " +
        "--disable-features=msSmartScreenProtection,msEdgeShoppingAssistant,msEdgeCollections,AutofillServerCommunication," +
        "OptimizationHints,MediaRouter,Translate,InterestFeedContentSuggestions";

    readonly StripWindow window;
    CoreWebView2Environment? env;
    CoreWebView2CompositionController? comp;
    (IDCompositionDevice Device, IDCompositionTarget Target, IDCompositionVisual Root)? dcomp;

    public static string WebFolder => Path.Combine(AppContext.BaseDirectory, "web");
    public static string UserDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline", "WebView2");

    /// <summary>A message the page posted, as JSON.</summary>
    public event Action<string>? Message;
    /// <summary>The page's web content stopped (its renderer or the browser process exited or hung).</summary>
    public event Action? Died;
    /// <summary>The page could not be loaded at all.</summary>
    public event Action<string>? Unusable;
    /// <summary>The page finished a navigation (true when it succeeded).</summary>
    public event Action<bool>? Navigated;

    public StripWeb(StripWindow window)
    {
        this.window = window;
        window.SizeChangedPx += Fit;
        window.ScaleChanged += Fit;
    }

    public CoreWebView2? Core => comp?.CoreWebView2;
    public string? RuntimeVersion => env?.BrowserVersionString;
    public bool Started => comp is not null;
    /// <summary>Requests refused because they were not for the page's own host (the self-check makes one).</summary>
    public int Blocked { get; private set; }
    public string? LastBlocked { get; private set; }

    /// <summary>Makes the environment and the visual on the window and loads the page.</summary>
    public async Task StartAsync()
    {
        if (!File.Exists(Path.Combine(WebFolder, "strip.html")))
        {
            Unusable?.Invoke("the app has no web folder");
            return;
        }
        try
        {
            var options = new CoreWebView2EnvironmentOptions(NoNetworkArguments)
            {
                EnableTrackingPrevention = false,       // its lists come from the network
                IsCustomCrashReportingEnabled = true,   // crash dumps stay on this PC instead of going to Microsoft
                AreBrowserExtensionsEnabled = false,
            };
            env ??= await CoreWebView2Environment.CreateAsync(null, UserDataFolder, options);
            await CreateViewAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Unusable?.Invoke("WebView2 could not start (" + e.Message + ")");
        }
    }

    async Task CreateViewAsync()
    {
        comp = await env!.CreateCoreWebView2CompositionControllerAsync(window.Handle);
        dcomp ??= DComp.Attach(window.Handle);
        comp.RootVisualTarget = dcomp.Value.Root;
        comp.DefaultBackgroundColor = Color.Transparent;
        comp.ShouldDetectMonitorScaleChanges = false;
        comp.IsVisible = true;
        Fit();
        dcomp.Value.Device.Commit();

        var core = comp.CoreWebView2;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDevToolsEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsBuiltInErrorPageEnabled = false;
        s.IsReputationCheckingRequired = false;   // SmartScreen would send URLs to Microsoft
        s.IsWebMessageEnabled = true;
        s.IsScriptEnabled = true;

        core.SetVirtualHostNameToFolderMapping(Host, WebFolder, CoreWebView2HostResourceAccessKind.Deny);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (IsOurs(e.Request.Uri)) return;
            e.Response = env!.CreateWebResourceResponse(null, 403, "Blocked", "");
            Blocked++;
            LastBlocked = e.Request.Uri;
        };
        core.NavigationStarting += (_, e) => { if (!IsOurs(e.Uri)) e.Cancel = true; };
        core.FrameNavigationStarting += (_, e) => { if (!IsOurs(e.Uri)) e.Cancel = true; };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.WebMessageReceived += (_, e) => { if (e.Source.StartsWith(Origin, StringComparison.Ordinal)) Message?.Invoke(e.WebMessageAsJson); };
        core.NavigationCompleted += (_, e) => Navigated?.Invoke(e.IsSuccess);
        core.ProcessFailed += OnProcessFailed;
        core.Navigate(PageUrl);
    }

    /// <summary>Only the page's own host, over https; nothing else is ever loaded.</summary>
    public static bool IsOurs(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase) && u.IsDefaultPort;

    void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                // Every view of this environment is gone: a new environment and view are made on Reload.
                DropView();
                env = null;
                Died?.Invoke();
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                Died?.Invoke();
                break;
        }
    }

    /// <summary>Loads the page from the start (after its web content stopped).</summary>
    public async void Reload()
    {
        try
        {
            if (comp is null) { await StartAsync(); return; }
            comp.CoreWebView2.Navigate(PageUrl);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The view itself is broken (for example its browser process went away): make a new one.
            DropView();
            await StartAsync();
        }
    }

    void DropView()
    {
        try { comp?.Close(); } catch (Exception e) when (e is not OutOfMemoryException) { }
        comp = null;
    }

    /// <summary>Runs one bridge call. Calls run in the order they are sent. Never throws.</summary>
    public async Task Run(string js)
    {
        if (comp is null) return;
        try { await comp.CoreWebView2.ExecuteScriptAsync(js); }
        catch (Exception e) when (e is not OutOfMemoryException) { Log.Write("script call failed: " + e.Message); }
    }

    /// <summary>The page fills the window, rasterised at the monitor's scale (page CSS px = physical px / scale).</summary>
    void Fit()
    {
        if (comp is null) return;
        comp.RasterizationScale = window.DpiScale;
        comp.Bounds = new Rectangle(Point.Empty, window.ClientSize);
    }

    public void Dispose()
    {
        DropView();
        dcomp = null;
    }
}
