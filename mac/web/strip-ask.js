// The Ask side of the strip controller: what the app last said Ask is doing, the clicks and keys that belong to an Ask
// card, and the messages they post. Split from strip.js so that file stays small. Needs ask.js loaded first, and is
// loaded before strip.js. Like the controller it never touches the DOM, so Node can test it.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  /** The data-act values that belong to Ask; strip.js adds them to the acts a click may carry. */
  const ASK_ACTS = ['ask', 'hear', 'askCancel', 'askClose', 'askMore', 'askPreset', 'askOlder', 'askNewer'];

  /**
   * `post(message)` sends a message to the app, `draw()` redraws the strip and `scroll(dir)` scrolls an answer card
   * (absent in Node). Returns what the controller needs to hold Ask's state and route its clicks and keys.
   */
  function createAskWiring({ post, draw, scroll }) {
    const ask = window.PresenterAsk.createAskState();   // what Ask is doing, as the app last said

    /** The user closed an answer or error card (a click on it, or a key). */
    function close() { post({ type: 'askClose' }); ask.close(); draw(); }

    /** The "more" mark on a long answer: scrolls it down one step, as the forward key does, and never closes the card. */
    function more() { if (ask.view().state === 'answer' && scroll) scroll(1); }

    return {
      view: () => ask.view(),
      closable: () => ask.closable(),
      /** The `ask` part of the controller's `configure`. */
      configure(o) { ask.configure(o); },
      /** The app says what it is doing (see PresenterAsk). Idle hides any card. */
      set(o) { ask.set(o); draw(); },
      close,
      more,
      /** A click whose act is Ask's: posts its message. False when the act is not one of Ask's. `el` is what was clicked
       *  (a chip says which prompt it is). A chip never closes the card: the app moves it on. */
      click(act, el) {
        if (act === 'ask') post({ type: 'askPress' });
        else if (act === 'hear') post({ type: 'hearSwitch' });
        else if (act === 'askCancel') post({ type: 'askCancel' });
        else if (act === 'askClose') close();
        else if (act === 'askMore') more();
        else if (act === 'askOlder' || act === 'askNewer') post({ type: act });
        else if (act === 'askPreset') { const preset = window.PresenterAsk.presetOf(el); if (preset) post({ type: 'askPreset', preset }); }
        else return false;
        return true;
      },
      /** The pace keys (Left slower, Right faster) while an answer card is up: they page to the older (`dir` below 0) or newer
       *  answer instead of changing pace, and the app moves the card. False when they should change pace as usual. */
      page(dir) {
        if (!ask.pages()) return false;
        post({ type: dir < 0 ? 'askOlder' : 'askNewer' });
        return true;
      },
      // On an answer the line keys step through its parts as through script lines: never past an end, never closing
      // it. On an error card they close it (there is nothing to read). Returns false when no card is up, so the
      // key moves the script as usual.
      key(dir) {
        if (!ask.closable()) return false;
        if (ask.view().state === 'answer') { if (ask.move(dir)) draw(); }
        else close();
        return true;
      },
    };
  }

  P.ASK_ACTS = ASK_ACTS;
  P.createAskWiring = createAskWiring;
})();
