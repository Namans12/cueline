namespace Cueline.Core;

/// <summary>
/// Ask about my screen (AskController+Screen.swift). The screen key does what the Ask key does, and the press that starts
/// listening also takes one picture of the screen under the pointer. The next press of either key, or a chip on the
/// listening card, sends it with the words heard. A listen that is cancelled drops it; a typed follow-up or a chip on an
/// answer card never carries one. If no picture could be taken the Ask is not sent: the error card says so.
/// </summary>
public sealed partial class AskController
{
    /// <summary>A picture being taken. `Wait`: the Ask that was sent before it came.</summary>
    sealed class Picture
    {
        public bool Done;
        public ScreenShot? Shot;
        public Action<ScreenShot?>? Wait;
    }

    Picture? picture;        // for the listen now going
    Picture? sentPicture;    // for the Ask being sent
    bool pictureArmed;       // the screen key began this press: the listen it starts takes a picture
    bool askedWithScreen;    // the Ask being answered carried one: it is never in the call's chat
    int unseen;              // how many of the newest exchanges the call's chat never saw: the next Ask sends them as text
    double pressedAt;

    /// <summary>The screen key came up. Its key down is the Ask key's.</summary>
    public void ScreenKeyUp()
    {
        if (!key.Up() || Recapping) return;
        var t = host.Now;
        if (ScreenAsk.TakesPicture(flow.State, picture is not null, t - pressedAt))
        {
            if (!host.Settings.ScreenKeyOn)
            {
                host.SetStatus(host.Settings.AskIncludeScreen ? ScreenAsk.AntigravityNote : ScreenAsk.OffNote, 5);
                return;
            }
            // With Keep listening on, this press sends at once: the picture is taken now, if there is anything to send.
            if (flow.State is AskState.Listening || Window() is { Length: > 0 }) TakePicture();
            else pictureArmed = true;
        }
        Pressed(new AskEvent.KeyUp(t));
        pictureArmed = false;
    }

    /// <summary>Settings, or a check: the screen key pressed without a hold.</summary>
    public void ScreenPress()
    {
        KeyDown();
        ScreenKeyUp();
    }

    /// <summary>A failure while still listening ends the listen with the error card; one that comes after the send is seen
    /// where the picture is waited for (Ask).</summary>
    void TakePicture()
    {
        var mine = picture = new Picture();
        host.TakePicture(shot =>
        {
            (mine.Done, mine.Shot) = (true, shot);
            if (mine.Wait is { } wait) wait(shot);
            else if (shot is null && picture == mine && flow.State is AskState.Listening) Event(new AskEvent.ScreenFailed(ScreenAsk.FailureText));
        });
    }

    /// <summary>At the send: the picture goes along if the switch is still on and the assistant can take it. Otherwise the
    /// Ask goes without it and the pill says why.</summary>
    Picture? PictureToSend()
    {
        var p = picture;
        picture = null;
        if (p is null || host.Settings.ScreenKeyOn) return p;
        host.SetStatus(host.Settings.AskIncludeScreen ? ScreenAsk.DroppedAntigravity : ScreenAsk.DroppedOff, 6);
        return null;
    }

    /// <summary>Runs `then` with the picture the Ask carries (null: none), once it is there. The Ask fails if there is none
    /// to be had.</summary>
    void WithPicture(int id, Action<ScreenShot?> then)
    {
        var p = sentPicture;
        sentPicture = null;
        if (p is null) { then(null); return; }
        void Go(ScreenShot? shot)
        {
            if (!answer.IsCurrent(id)) return;
            if (shot is not null) { then(shot); return; }
            EndAnswer();
            Event(new AskEvent.Failed(ScreenAsk.FailureText));
        }
        if (p.Done) Go(p.Shot); else p.Wait = Go;
    }
}
