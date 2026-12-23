namespace Cueline.Core;

/// <summary>One picture of the screen as a JPEG, cut to size. It lives in memory for one Ask, and in a file only for the
/// moment Codex reads it.</summary>
public sealed record ScreenShot(byte[] Jpeg, int Width, int Height);

/// <summary>The rules of an Ask about the screen (ScreenAsk.swift).</summary>
public static class ScreenAsk
{
    /// <summary>The error card when no picture could be taken. The Ask is not sent. (Windows has no permission to allow.)</summary>
    public const string FailureText = "Cueline can't take a picture of your screen right now, so nothing was sent. Try again.";
    public const string AntigravityNote = "Antigravity can't take pictures.";
    public const string OffNote = "Ask can include my screen is off. See Settings, Ask.";
    /// <summary>Said when the picture was taken but the switch, or the assistant, changed before the send.</summary>
    public const string DroppedOff = "No picture sent: Ask can include my screen is off.";
    public const string DroppedAntigravity = "No picture sent. " + AntigravityNote;

    /// <summary>The card's question line for a screen Ask.</summary>
    public static string Label(string question) => "Screen: " + question;

    /// <summary>Whether a press of the screen key takes a picture now: the press that starts listening does, and the one that
    /// ends it only when nothing was taken yet and it was not the hold that cancels (`held` seconds).</summary>
    public static bool TakesPicture(AskState state, bool hasPicture, double held) =>
        state is not AskState.Listening || (!hasPicture && held < AskFlow.HoldToCancel - 1e-9);

    /// <summary>The picture's size limits. The assistants shrink big pictures themselves, so more pixels only cost time.</summary>
    public const int MaxLong = 1600, RetryLong = 1200, MaxBytes = 3_000_000;
    public const int Quality = 80, RetryQuality = 60;

    /// <summary>A screen's size cut to `maxLong` on its long side, its shape kept: never larger, and even numbers when cut.
    /// Null for no size at all.</summary>
    public static (int Width, int Height)? Fit(int width, int height, int maxLong = MaxLong)
    {
        if (width <= 0 || height <= 0) return null;
        var longest = Math.Max(width, height);
        if (longest <= maxLong) return (width, height);
        int Even(int v) => Math.Max(2, (int)Math.Round((double)v * maxLong / longest / 2, MidpointRounding.AwayFromZero) * 2);
        return (Even(width), Even(height));
    }
}
