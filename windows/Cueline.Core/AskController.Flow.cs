namespace Cueline.Core;

/// <summary>Feeds AskFlow, carries out what it decides, and runs the one-second clock (AskController+Flow.swift).</summary>
public sealed partial class AskController
{
    /// <summary>`resume`: false to close a card without giving back what it paused.</summary>
    void Event(AskEvent e, bool resume = true)
    {
        flow.KeepOnSend = host.Settings.AskKeepListening;
        foreach (var effect in flow.Handle(e, resume && playback.WasRunning))
            switch (effect)
            {
                case AskEffect.PausePlayback: if (playback.Pause() is not null) host.Pause(); break;
                case AskEffect.ResumePlayback: if (playback.Resume() is not null) host.Resume(); break;
                case AskEffect.StartListening: StartListening(); break;
                case AskEffect.StopListening: StopListening(); break;
                case AskEffect.KeepListening: KeepListening(); break;
                case AskEffect.Send: Send(); break;
                case AskEffect.CancelAnswer: EndAnswer(); break;
                case AskEffect.Note n when flow.State is AskState.Listening: Show(n.Text); break;
                case AskEffect.Note n: host.SetStatus(n.Text, 5); break;
            }
        if (flow.State is not AskState.Answer) pluginCard = null;
        if (flow.State is AskState.Idle)
        {
            playback.End();
            request = null;
            reusesHeard = false;
            LiveCard();
            EndAnswer();
            ticker?.Dispose();
            ticker = null;
        }
        else
        {
            if (flow.State is AskState.Listening)
            {
                EndAnswer();
                LiveCard();
            }
            ticker ??= host.After(1, Tick);
        }
        if (flow.State is not AskState.Listening) picture = null;   // it is for the listen that took it
        if (flow.State is not AskState.Answer)   // the field lives only on an answer card
        {
            questionCard = false;
            if (typing) EndTyping();
        }
        Render();
    }

    void Tick()
    {
        ticker = null;
        Event(new AskEvent.Tick(host.Now));   // starts the next second, unless Ask is idle now
        TypingTick();
    }

    /// <summary>Stops an assistant still running for an earlier or closed question; its events are dropped.</summary>
    void EndAnswer()
    {
        runner.Cancel();
        answer.Drop();
        sentPicture = null;
        StopWaiting();
    }

    void StopWaiting()
    {
        waitingForContext = null;
        contextTimeout?.Dispose();
        contextTimeout = null;
    }

    void StartListening()
    {
        note = "";
        heardCallSent = false;
        heard = new AskTranscript();
        hearing = null;
        listenedAt = host.Now;
        picture = null;
        if (pictureArmed) TakePicture();
        ears.Start(host.Settings.AskHearing);
    }

    /// <summary>Stops the listen and keeps what it heard, also when it was cancelled.</summary>
    void StopListening()
    {
        heard = ears.Stop();
        if (heard.HasWords) lastHeard = heard.Text;
    }

    void HeardUpdate(AskTranscript t)
    {
        if (LiveOn) kept.Heard(t, host.Now);
        if (flow.State is not AskState.Listening) return;
        hearing = t;
        Event(new AskEvent.Sendable(t.HasWords));
        if (!t.HeardCall || heardCallSent) return;
        heardCallSent = true;
        Event(new AskEvent.HeardCall());
    }

    /// <summary>A note goes on the listening card; with no card it shows in the strip's pill for a few seconds.</summary>
    void Show(string text)
    {
        if (flow.State is AskState.Listening) { note = text; Render(); }
        else if (flow.State is AskState.Idle) host.SetStatus(text, 5);
    }
}
