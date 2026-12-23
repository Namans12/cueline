namespace Cueline.Core;

/// <summary>
/// End Call and Write Recap (AskController+Recap.swift). One request, on its own runner, reads the call's log and writes a
/// summary and the action items. The recap is a card, kept in history, and a Markdown file only when the presenter picked
/// a folder. Then a new call starts. If it fails the call is kept, so it can be tried again.
/// </summary>
public sealed partial class AskController
{
    public const string WritingText = "Writing recap\u2026";
    public const string RecapBusy = "Cueline is writing a recap. Try again in a moment.";

    /// <summary>The recap being written: the call as it was when End Call was chosen.</summary>
    sealed record RecapJob(int Id, Assistant Assistant, CallLog Log, string Title, DateTime At, string? Folder);

    readonly IAskRunner recapRunner;     // its own: a recap must never cancel an Ask, nor an Ask the recap
    readonly AskAnswer recapAnswer = new();
    readonly CallLog callLog = new();
    RecapJob? job;
    string callTitle = "";               // for the recap's heading and file name
    bool callEnded;                      // history and the chat stay to read until the next call's first Ask

    public bool Recapping => job is not null;

    /// <summary>The tray's item is on: there is an answered Ask or Keep listening heard words, no recap is running, and no answer is still arriving (it is
    /// in no log yet, so ending the call would lose it).</summary>
    public bool CanEndCall => job is null && HasCall && !Streaming;

    bool HasCall => !callLog.IsEmpty || kept.HasWords;
    bool OnRecapCard => history.Shown is { Recap: true };

    /// <summary>A new Ask would start the next call under the recap.</summary>
    bool RecapRefuses()
    {
        if (job is null) return false;
        host.SetStatus("Writing the recap. Ask is back in a moment.", 3);
        return true;
    }

    public void EndCall()
    {
        if (!CanEndCall) return;
        if (flow.State is AskState.Listening or AskState.Thinking) Event(new AskEvent.Cancel());   // nothing answered yet
        Put(WritingText);
        Live(new LiveEvent.Stop());   // nothing more is heard; the words stay until the recap is in
        var s = host.Settings;
        var plan = RecapPrompt.Plan(chats.Begin());
        var now = job = new(recapAnswer.Begin(), chats.Assistant, callLog.Copy(), callTitle, DateTime.Now, s.AskRecapFolder);
        var log = now.Assistant == Assistant.Antigravity ? now.Log.Copy(RecapPrompt.CommandLineLimit) : now.Log;
        var words = kept.Text(now.Assistant == Assistant.Antigravity ? RecapPrompt.CommandLineLimit : RecapPrompt.TranscriptLimit);
        recapRunner.Ask(new(now.Assistant, RecapPrompt.User(log, now.Title, words), s.AskModel, plan,
            RecapPrompt.RulesFor(s.AskMode, s.AskInstructions), RecapPrompt.TimeoutSeconds), e => RecapEvent(e, now));
    }

    void RecapEvent(ClaudeEvent e, RecapJob of)
    {
        if (job != of) return;   // the recap's chat id is never reported: it must not become the call's chat
        var outcome = recapAnswer.Take(e, of.Id, of.Assistant);
        switch (outcome.Kind)
        {
            case AskOutcomeKind.Done when recapAnswer.StoppedToolCall: RecapFailed("The assistant tried to use a tool, so the recap is not complete."); break;
            case AskOutcomeKind.Done when RecapFile.Split(outcome.Text) is null: RecapFailed("The recap did not come back with a Summary and Action items."); break;
            case AskOutcomeKind.Done: RecapFinished(outcome.Text, of); break;
            case AskOutcomeKind.CutOff: RecapFailed("The recap was cut off before it finished."); break;
            case AskOutcomeKind.Failed: RecapFailed(outcome.Text); break;
        }
    }

    /// <summary>The card, history, the file if a folder is set, and then a new call.</summary>
    void RecapFinished(string text, RecapJob done)
    {
        job = null;
        memory.Clear();
        ForgetWords();
        unseen = 0;
        callEnded = true;
        history.Add(new(RecapPrompt.Label, text, Recap: true));
        CloseTyping(closeBlank: false);
        questionCard = false;
        pluginCard = null;
        recorded = true;
        history.OpenNewest();
        Event(new AskEvent.Show());
        if (done.Folder is { } folder)
            host.SaveRecap(folder, done.Title, done.At, RecapFile.Markdown(done.Title, done.At, text, done.Log),
                failure => host.SetStatus(failure ?? "Recap saved.", failure is null ? 6 : 10));
    }

    void RecapFailed(string why)
    {
        job = null;
        recapRunner.Cancel();
        why = why.Trim();
        if (why.Length > 0 && !".!?".Contains(why[^1])) why += ".";
        // A script loaded meanwhile started a new call: there is nothing to try again from.
        Put($"The recap did not work. {why}" + (HasCall ? " The call is kept: choose End Call and Write Recap to try again." : ""));
    }

    /// <summary>Nothing of the call's words is left to work from.</summary>
    void ForgetWords()
    {
        callLog.Clear();
        kept.Clear(host.Now);
        callTitle = "";
        heard = new AskTranscript();
        lastHeard = "";
        request = null;
    }
}
