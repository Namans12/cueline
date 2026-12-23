namespace Cueline.Core;

/// <summary>What the page shows (AskController+Page.swift).</summary>
public sealed partial class AskController
{
    void Render()
    {
        object card = flow.State switch
        {
            AskState.Listening => new { state = "listening", note },
            AskState.Thinking => new { state = "thinking" },
            AskState.Answer when pluginCard is not null => new { state = "answer", question = "", answer = pluginCard },
            AskState.Answer => new { state = "answer", question, answer = answer.Shown },
            AskState.Error e => new { state = "error", note = e.Message },
            _ => new { state = "idle" },
        };
        var js = Bridge.Call("ask", card);
        if (js == lastShown) return;
        lastShown = js;
        host.Send("ask", card);
    }
}
