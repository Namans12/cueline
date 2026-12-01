namespace Cueline.Core;

/// <summary>Where the strip's page is: started and showing its built-in sample, loading the stored script, or live.</summary>
public enum PagePhase { WaitingForSample, Restoring, Live }

/// <summary>What a "loaded" message from the page means to the app.</summary>
public enum LoadedStep
{
    /// <summary>The page's start-up sample: configure the page and bring the stored script back.</summary>
    PageReady,
    /// <summary>The stored script is in: restore its line and pace.</summary>
    FinishRestore,
    /// <summary>A script the app asked for (Open, Paste, a drop, a recent): remember it.</summary>
    Record,
    /// <summary>A load nobody asked for while live: the page started again by itself, and this is its sample.
    /// Treated like start-up, so the look and the stored script come back.</summary>
    Restart,
}

/// <summary>Port of PageLifecycle.swift.</summary>
public static class PageLifecycle
{
    public static LoadedStep Step(PagePhase phase, bool hasPending) => phase switch
    {
        PagePhase.WaitingForSample => LoadedStep.PageReady,
        PagePhase.Restoring => LoadedStep.FinishRestore,
        _ => hasPending ? LoadedStep.Record : LoadedStep.Restart,
    };
}

/// <summary>
/// How often the page may be started again after its web process dies: `limit` times within `window` seconds.
/// Past that the app hides the strip instead of looping.
/// </summary>
public sealed class RestartBudget(int limit = 3, double window = 60)
{
    readonly List<double> times = [];

    public int Limit => limit;
    public double Window => window;

    /// <summary>`now` in seconds on any steady clock. True (and counted) when one more restart is allowed.</summary>
    public bool Allow(double now)
    {
        times.RemoveAll(t => now - t >= window);
        if (times.Count >= limit) return false;
        times.Add(now);
        return true;
    }
}

/// <summary>Which of the page's WebView2 processes failed (the CoreWebView2ProcessFailedKind values that matter).</summary>
public enum WebFailure { BrowserExited, RendererExited, RendererUnresponsive, Other }

/// <summary>What the strip does about a failed process.</summary>
public enum WebRecovery
{
    /// <summary>Nothing, and not counted toward RestartBudget.</summary>
    None,
    /// <summary>Count it (PageSession.Died) and load the page again in the same view.</summary>
    Reload,
    /// <summary>Count it and, once the old browser process has fully exited, make a new environment and view.</summary>
    NewEnvironment,
}

public static class WebFailures
{
    /// <summary>Only a process that ended counts, as on the Mac (WebKit reports a web process that terminated, not
    /// one that hangs). A renderer that stops responding is left alone: if it ends, RendererExited follows.</summary>
    public static WebRecovery For(WebFailure f) => f switch
    {
        WebFailure.BrowserExited => WebRecovery.NewEnvironment,
        WebFailure.RendererExited => WebRecovery.Reload,
        _ => WebRecovery.None,
    };
}

/// <summary>What the app tells the user, once, when it gives up on the strip.</summary>
public static class StripFailure
{
    public const string Title = "The Cueline strip stopped working.";
    public const string Message = "Quit and reopen Cueline to bring it back. Your script and its place are saved.";

    /// <summary>WebView2 could not start at all (its runtime is missing or broken): reopening will not help.</summary>
    public const string RuntimeTitle = "The Cueline strip can't start.";
    public const string RuntimeMessage =
        "Cueline needs the Microsoft Edge WebView2 Runtime, which comes with Windows 11 and current Windows 10. " +
        "Install it from Microsoft, then open Cueline again.";

    /// <summary>The strip's page is not next to Cueline.exe.</summary>
    public const string FilesMessage = "Some of Cueline's files are missing. Install Cueline again, then open it.";

    public static (string Title, string Message) For(StripProblem p) => p switch
    {
        StripProblem.NoRuntime => (RuntimeTitle, RuntimeMessage),
        StripProblem.MissingFiles => (RuntimeTitle, FilesMessage),
        _ => (Title, Message),
    };
}

/// <summary>Why the strip cannot be shown in this run.</summary>
public enum StripProblem
{
    /// <summary>Its page kept stopping (RestartBudget).</summary>
    Stopped,
    /// <summary>WebView2 could not start the first time.</summary>
    NoRuntime,
    /// <summary>The page's files are missing.</summary>
    MissingFiles,
}
