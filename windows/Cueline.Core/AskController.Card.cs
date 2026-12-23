namespace Cueline.Core;

/// <summary>What the page shows (AskController+Page.swift).</summary>
public sealed partial class AskController
{
    void Render()
    {
        Dictionary<string, object> card = flow.State switch
        {
            AskState.Listening when picture is not null => new() { ["state"] = "listening", ["note"] = note, ["screen"] = true },
            AskState.Listening => new() { ["state"] = "listening", ["note"] = note },
            AskState.Thinking => new() { ["state"] = "thinking" },
            AskState.Answer => AnswerCard(),
            AskState.Error e => new() { ["state"] = "error", ["note"] = e.Message },
            _ => new() { ["state"] = "idle" },
        };
        if (LiveOn) card["live"] = true;   // the dot on the hear pill, hollow while nothing is heard
        if (LiveOn && !LiveHearing) card["livePaused"] = true;
        var js = Bridge.Call("ask", card);
        if (js == lastShown) return;
        lastShown = js;
        host.Send("ask", card);
    }

    /// <summary>A plugin card, an old answer chosen by paging, or the live answer. A whole answer and an old one say where
    /// they are in the history, so the page can draw the pager.</summary>
    Dictionary<string, object> AnswerCard()
    {
        if (questionCard) return new() { ["state"] = "answer", ["typeCard"] = true, ["input"] = typing };
        var card = new Dictionary<string, object> { ["state"] = "answer" };
        var at = history.Viewing ?? history.Count - 1;
        var shown = history.Shown ?? new(question, answer.Shown);
        card["question"] = pluginCard is null ? shown.Question : "";
        card["answer"] = pluginCard ?? shown.Answer;
        if (pluginCard is null && (history.Viewing is not null || recorded) && history.Count > 0) card["history"] = new { index = at, count = history.Count };
        if (pluginCard is null && OnRecapCard) card["recap"] = true;   // the page leaves the chips off
        if (typing) card["input"] = true;
        return card;
    }
}
