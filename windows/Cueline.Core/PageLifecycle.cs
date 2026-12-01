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

/// <summary>What the app tells the user, once, when it gives up on the strip.</summary>
public static class StripFailure
{
    public const string Title = "The Cueline strip stopped working.";
    public const string Message = "Quit and reopen Cueline to bring it back. Your script and its place are saved.";
}
