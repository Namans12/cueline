namespace Cueline.Core;

/// <summary>Paging back through this call's answers (AskController+History.swift). It only changes the card: nothing is
/// sent, and nothing goes into memory or history again.</summary>
public sealed partial class AskController
{
    readonly AskHistory history = new();
    bool recorded;   // the answer on the card is whole and in `history`

    /// <summary>An answer is still arriving: it is not in history yet, and paging away would hide it.</summary>
    bool Streaming => flow.State is AskState.Answer && pluginCard is null && !questionCard && history.Viewing is null && !recorded;

    /// <summary>Left or Right on an answer card, or a click on its pager: one entry older (`dir` below 0) or newer.</summary>
    public void PageHistory(int dir)
    {
        if (flow.State is not AskState.Answer || pluginCard is not null || questionCard || Streaming) return;
        if (!history.Page(dir)) return;
        if (typing && OnRecapCard) CloseTyping(closeBlank: false);   // nothing is typed from the recap card
        else Render();
    }

    /// <summary>The Show last answer key. With an answer card up it steps one older, like Left. Otherwise it opens the
    /// newest answer, over a plugin card, an error card or one that holds only the field. Nothing while Ask listens or thinks.</summary>
    public void HistoryKey()
    {
        if (flow.State is AskState.Listening or AskState.Thinking || Recapping) return;
        if (flow.State is AskState.Answer && pluginCard is null && !questionCard) { PageHistory(-1); return; }
        if (!history.OpenNewest()) return;
        CloseTyping(closeBlank: false);
        pluginCard = null;
        questionCard = false;
        Event(new AskEvent.Show());
    }

    /// <summary>The card is the live one, or gone.</summary>
    void LiveCard()
    {
        history.StopViewing();
        recorded = false;
    }
}
