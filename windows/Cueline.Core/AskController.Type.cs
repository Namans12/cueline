namespace Cueline.Core;

/// <summary>
/// Typing a follow-up on the strip (AskController+Type.swift). The field opens from the Type chip on an answer card, or
/// with the Type a follow-up key, which from idle opens a card that holds only the field. Return sends the text as a
/// new Ask, without listening. Escape, the x, 30 s with no key, a click into another app, hiding the strip or a new
/// script closes it, and the strip gives the keyboard back.
/// </summary>
public sealed partial class AskController
{
    /// <summary>Seconds with no key before the field closes, so a forgotten field never keeps the keyboard.</summary>
    public const double TypingIdleLimit = 30;

    bool typing;          // the field is open and the strip has the keyboard
    bool questionCard;    // the card up holds only the field
    bool typedFromIdle;   // the typed question came from that card: it goes with no heard words
    double typedAt;       // the last key in the field

    /// <summary>The Type chip or the key. Nothing while Ask listens or thinks, or while the strip is hidden.</summary>
    public void OpenTyping()
    {
        // Not from the recap card: it would start a new call from a card that looks like part of this one.
        if (flow.State is AskState.Listening or AskState.Thinking || Recapping || OnRecapCard) return;
        var onAnswer = flow.State is AskState.Answer && pluginCard is null;
        if (!host.BeginTyping()) return;
        typing = true;
        typedAt = host.Now;
        if (onAnswer) { Render(); return; }
        pluginCard = null;
        LiveCard();
        questionCard = true;
        Event(new AskEvent.Show());
    }

    /// <summary>Return in the field. An empty field stays open. The last words heard and the call's memory go with the
    /// text, but a question typed from idle goes with no heard words: it is not about what was said last.</summary>
    public void SendTyped(string raw)
    {
        if (!typing || AskRequest.Typed(raw) is not { } typed) return;
        EndTyping();
        typedFromIdle = questionCard;
        questionCard = false;
        request = typed;
        var window = typedFromIdle ? null : Window();
        reusesHeard = window is not { Length: > 0 };
        liveHeard = window;
        Event(new AskEvent.Typed(host.Now));
        liveHeard = null;
    }

    /// <summary>Closes the field and gives the keyboard back. A card that held only the field closes with it
    /// (`closeBlank`); an answer card stays. `hiding`: the strip is hidden next. `resume`: false when a new script is
    /// loading, so that closing the card does not start it playing.</summary>
    public void CloseTyping(bool closeBlank = true, bool hiding = false, bool resume = true)
    {
        if (!typing) return;
        EndTyping(hiding);
        if (closeBlank && questionCard) Event(new AskEvent.Close(), resume);
        else Render();
    }

    /// <summary>The page saw a key in the field (it reports at most one a second).</summary>
    public void TypingActivity() => typedAt = host.Now;

    void TypingTick()
    {
        if (typing && host.Now - typedAt >= TypingIdleLimit) CloseTyping();
    }

    void EndTyping(bool hiding = false)
    {
        typing = false;
        host.EndTyping(hiding);
    }
}
