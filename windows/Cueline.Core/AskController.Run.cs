namespace Cueline.Core;

/// <summary>Sends a question to the user's assistant and turns what streams back into the card (AskController+Run.swift).</summary>
public sealed partial class AskController
{
    /// <summary>Asks the page for the script lines around the current one; with no reply in 0.5 s it sends without.</summary>
    void Send()
    {
        var id = answer.Begin();
        if (callEnded)   // this Ask is the new call's first
        {
            history.Clear();
            chats.Reset();
            callEnded = false;
        }
        LiveCard();
        askedCall = call;
        flow.AnswerLimit = host.Settings.AskAssistant.TimeoutSeconds();
        // Fixed now: the prompt is built after the page's script lines arrive, and a script loaded meanwhile clears `heard`
        // and `request`. A chip with no words in this listen works on the last words heard in this call.
        var words = liveHeard ?? heard.Text;
        liveHeard = null;
        sentFromWindow = LiveOn && !typedFromIdle;
        if (sentFromWindow)
        {
            kept.Asked(host.Now);
            if (words.Length > 0) lastHeard = words;
        }
        sentPicture = PictureToSend();
        askedWithScreen = sentPicture is not null;
        var plain = request?.Label ?? AskQuestion.Pick(words);
        question = askedWithScreen ? ScreenAsk.Label(plain) : plain;   // memory and the recap keep the plain question
        askedQuestion = request?.Remembered ?? plain;
        askedHeard = reusesHeard ? "" : words;
        sentRequest = request;
        sentHeard = typedFromIdle ? "" : request is not null && words.Length == 0 ? lastHeard : words;
        request = null;
        reusesHeard = typedFromIdle = false;
        waitingForContext = id;
        contextTimeout = host.After(0.5, () => Context(ScriptContext.None));
        host.Send("askContext");
    }

    /// <summary>The script lines the page gave. Only they, the words heard, this call's earlier exchanges (unless the chat
    /// it continues holds them), the recent text of a Claude chat picked to be copied and the picture the screen key took
    /// leave the PC, through the user's own assistant.</summary>
    public void Context(ScriptContext script)
    {
        if (waitingForContext is not { } id) return;
        StopWaiting();
        if (script.Title.Length > 0) callTitle = script.Title;
        if (!answer.IsCurrent(id)) return;
        var plan = askedWithScreen ? chats.BeginForScreen() : chats.Begin();
        if (plan.ExcerptOf is { } picked) host.ReadChat(picked, text => { if (answer.IsCurrent(id)) Ask(id, script, plan, text); });
        else Ask(id, script, plan, null);
    }

    void Ask(int id, ScriptContext script, ChatPlan plan, string? pickedChat) => WithPicture(id, shot =>
    {
        // The chat it continues holds this call's earlier exchanges, but for the screen Asks, which are never in it.
        var earlier = plan.IncludeEarlier ? memory.Exchanges : [.. memory.Exchanges.TakeLast(unseen)];
        var s = host.Settings;
        runner.Ask(new(chats.Assistant, AskPrompt.User(sentHeard, script, earlier, pickedChat, sentRequest, shot is not null), s.AskModel, plan,
            AskPrompt.RulesFor(s.AskMode, s.AskInstructions, shot is not null), Screen: shot), e => Answered(e, id));
    });

    void Answered(ClaudeEvent e, int id)
    {
        var thisCall = askedCall == call;
        if (e is ClaudeEvent.Session s && answer.IsCurrent(id) && thisCall && !askedWithScreen) chats.Reported(s.Id);
        var outcome = answer.Take(e, id, chats.Assistant);
        if (outcome.Kind == AskOutcomeKind.Ignore) return;
        if (thisCall)
        {
            memory.Record(askedQuestion, outcome, askedHeard);
            history.Record(question, outcome);
            callLog.Record(askedQuestion, askedHeard, outcome, DateTime.Now);
        }
        if (outcome.Kind is AskOutcomeKind.Done or AskOutcomeKind.CutOff)
        {
            if (thisCall && askedWithScreen) unseen++;
            else if (thisCall)
            {
                chats.Finished(outcome);
                unseen = 0;   // it carried them
            }
            if (thisCall && sentFromWindow) kept.Answered();   // the next window begins after it
            recorded = true;
        }
        if (answer.StoppedToolCall) runner.Cancel();   // so it does not loop on tokens
        Event(outcome.Kind switch
        {
            AskOutcomeKind.Text => new AskEvent.AnswerStarted(),
            AskOutcomeKind.Failed => new AskEvent.Failed(outcome.Text + (answer.StoppedToolCall && chats.ResumedPicked ? AskAnswer.ToolCallAdvice : "")),
            _ => new AskEvent.AnswerDone(),   // a cut-off answer keeps its text, marked, on the answer card
        });
    }
}
