using Cueline.Core;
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

    /// <summary>Runs before the page's own code: the page starts with its sample in Paper, so it stays see-through until
    /// the app has put the user's look and script in (Reveal), or for 4 seconds at most. Done here because the page
    /// is shared with the Mac.</summary>
    const string HiddenAtStart =
        "(()=>{const s=new CSSStyleSheet();s.replaceSync('html{opacity:0!important}');document.adoptedStyleSheets=[s];" +
        "window.cuelineReveal=()=>{document.adoptedStyleSheets=[]};setTimeout(window.cuelineReveal,4000)})()";
    public const string Reveal = "window.cuelineReveal&&window.cuelineReveal()";

    readonly StripWindow window;
    CoreWebView2Environment? env;
    CoreWebView2CompositionController? comp;
    (IDCompositionDevice Device, IDCompositionTarget Target, IDCompositionVisual Root)? dcomp;

    public static string WebFolder => Path.Combine(AppContext.BaseDirectory, "web");
    public static string UserDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline", "WebView2");

    /// <summary>A message the page posted, as JSON.</summary>
    public event Action<string>? Message;
    /// <summary>The page's web content stopped (its renderer or the browser process exited), or starting it again
    /// failed. Every one counts toward the restart budget.</summary>
    public event Action? Died;
    /// <summary>The page could not be loaded at all.</summary>
    public event Action<StripProblem, string>? Unusable;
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

    /// <summary>Makes the environment and the visual on the window and loads the page. At first start a failure
    /// makes the strip unusable (Unusable); on a restart it counts as the page dying again.</summary>
    public async Task StartAsync(bool restart = false)
    {
        if (!File.Exists(Path.Combine(WebFolder, "strip.html")))
        {
            Unusable?.Invoke(StripProblem.MissingFiles, "the app has no web folder");
            return;
        }
        try
        {
            if (restart && FailRestartsForCheck > 0)
            {
                FailRestartsForCheck--;
                throw new InvalidOperationException("a restart failed on purpose (--windows-check)");
            }
            var options = new CoreWebView2EnvironmentOptions(NoNetworkArguments)
            {
                EnableTrackingPrevention = false,       // its lists come from the network
                IsCustomCrashReportingEnabled = true,   // crash dumps stay on this PC instead of going to Microsoft
                AreBrowserExtensionsEnabled = false,
            };
            if (env is null)
            {
                env = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, options);
                var gone = new TaskCompletionSource();
                env.BrowserProcessExited += (_, _) => gone.TrySetResult();
                exited = gone.Task;
            }
            await CreateViewAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (restart) await RestartFailed(e);
            else Unusable?.Invoke(StripProblem.NoRuntime, "WebView2 could not start (" + e.Message + ")");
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
        await core.AddScriptToExecuteOnDocumentCreatedAsync(HiddenAtStart);
        core.Navigate(PageUrl);
    }

    /// <summary>Only the page's own host, over https; nothing else is ever loaded.</summary>
    public static bool IsOurs(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase) && u.IsDefaultPort;

    void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        var failure = e.ProcessFailedKind switch
        {
            CoreWebView2ProcessFailedKind.BrowserProcessExited => WebFailure.BrowserExited,
            CoreWebView2ProcessFailedKind.RenderProcessExited => WebFailure.RendererExited,
            CoreWebView2ProcessFailedKind.RenderProcessUnresponsive => WebFailure.RendererUnresponsive,
            _ => WebFailure.Other,
        };
        switch (WebFailures.For(failure))
        {
            case WebRecovery.NewEnvironment:
                // Every view of this environment is gone. The new environment is made on Reload, once the old one's
                // processes have all exited and let go of the user data folder (or after a few seconds).
                restartAfter = exited;
                DropView();
                env = null;
                Died?.Invoke();
                break;
            case WebRecovery.Reload:
                Died?.Invoke();
                break;
            default:
                if (failure == WebFailure.RendererUnresponsive) Log.Write("the strip's page is not responding");
                break;
        }
    }

    /// <summary>Loads the page from the start (after its web content stopped). A new environment or view that
    /// cannot be made counts as the page dying again (Died, so RestartBudget decides), a moment later.</summary>
    public async void Reload()
    {
        try
        {
            if (comp is null)
            {
                await Task.WhenAny(restartAfter, Task.Delay(ExitWaitMs));
                await StartAsync(restart: true);
                return;
            }
            comp.CoreWebView2.Navigate(PageUrl);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The view itself is broken (for example its browser process went away): make a new one.
            DropView();
            await StartAsync(restart: true);
        }
    }

    const int ExitWaitMs = 3000, RetryMs = 1000;
    /// <summary>Completes when the current environment's processes have all exited (BrowserProcessExited).</summary>
    Task exited = Task.CompletedTask;
    Task restartAfter = Task.CompletedTask;

    /// <summary>Verification only (`--windows-check`): this many restarts fail as if WebView2 could not start.</summary>
    internal static int FailRestartsForCheck;

    async Task RestartFailed(Exception e)
    {
        Log.Write("the strip's page could not be started again: " + e.Message);
        DropView();
        await Task.Delay(RetryMs);
        Died?.Invoke();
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

    /// <summary>Gives the page the keyboard. Its window must be the active one.</summary>
    public void Focus() => comp?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);

    /// <summary>A real mouse event for the follow-up field, in client pixels (see StripInput.Field).</summary>
    public void Mouse(bool? down, Point at) => comp?.SendMouseInput(
        down switch { true => CoreWebView2MouseEventKind.LeftButtonDown, false => CoreWebView2MouseEventKind.LeftButtonUp, _ => CoreWebView2MouseEventKind.Move },
        down == false ? CoreWebView2MouseEventVirtualKeys.None : CoreWebView2MouseEventVirtualKeys.LeftButton, 0, at);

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
