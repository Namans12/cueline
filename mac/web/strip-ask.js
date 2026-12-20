// The Ask side of the strip controller: what the app last said Ask is doing, the clicks and keys that belong to an Ask
// card, and the messages they post. Split from strip.js so that file stays small. Needs ask.js loaded first, and is
// loaded before strip.js. Like the controller it never touches the DOM, so Node can test it.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  /** The data-act values that belong to Ask; strip.js adds them to the acts a click may carry. The last four are not
   *  clicks but messages the follow-up field posts (typeKey and box below); a click on them does nothing. This is not
   *  the list of messages: tests/presenter-messages.test.js checks what the page posts against AppDelegate.handle. */
  const ASK_ACTS = ['ask', 'hear', 'askCancel', 'askClose', 'askMore', 'askPreset', 'askOlder', 'askNewer', 'askType',
    'askTyped', 'askTypeClose', 'askTypeActivity', 'askTypeBox'];
  /** Seconds between two activity reports from the field: the app only needs to know it is still in use (its idle limit is 30 s). */
  const ACTIVITY_EVERY = 1;

  /**
   * `post(message)` sends a message to the app, `draw()` redraws the strip, `scroll(dir)` scrolls an answer card
   * (absent in Node) and `now()` is the clock in seconds. Returns what the controller needs to hold Ask's state and
   * route its clicks and keys.
   */
  function createAskWiring({ post, draw, scroll, now }) {
    const ask = window.PresenterAsk.createAskState();   // what Ask is doing, as the app last said
    let activityAt = null;   // when the field last reported a key
    let lastBox = '';        // the field's frame last reported, so an unchanged one is not sent again

    /** Tells the app the field is in use, at most once every ACTIVITY_EVERY seconds. */
    function activity() {
      const t = now ? now() : 0;
      if (activityAt === null || t - activityAt >= ACTIVITY_EVERY) { activityAt = t; post({ type: 'askTypeActivity' }); }
    }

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
        else if (act === 'askType') { if (ask.view().types) post({ type: 'askType' }); }
        else return false;
        return true;
      },
      /**
       * A key pressed in the follow-up field: Return posts the text (trimmed; an empty field posts nothing), Escape asks
       * the app to close the field, and any other key tells the app the field is in use, at most once a second.
       * Returns true when the page should stop the key's default action (Return, Escape, and Tab, which would move the
       * focus out of the field). Arrow keys stay in the field: they move the caret, never the answer or the script.
       * `composing`: an input method owns the key (Japanese, Chinese, Korean). Its Return picks a conversion and its
       * Escape cancels one, so they only count as activity and are left to the input method.
       */
      typeKey(key, value, composing) {
        if (composing) { activity(); return false; }
        if (key === 'Enter') {
          const text = String(value == null ? '' : value).trim();
          if (text) post({ type: 'askTyped', text });
          return true;
        }
        if (key === 'Escape') { post({ type: 'askTypeClose' }); return true; }
        activity();
        return key === 'Tab';
      },
      /** Typing that is not a key the page sees (an input method's conversion, a paste or a cut with the mouse): the field
       *  is in use, so the app's 30 s limit starts again. Throttled with the keys. */
      typeActivity: activity,
      /** After each render: where the field is (`{ left, top, width, height }` in page pixels), or null when it is not
       *  drawn. The app passes a press inside it to the field. Sent only when it changes. */
      box(r) {
        if (!r) { lastBox = ''; return; }
        const m = { type: 'askTypeBox', x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) };
        const key = [m.x, m.y, m.w, m.h].join(',');
        if (key === lastBox || !(m.w > 0 && m.h > 0)) return;
        lastBox = key;
        post(m);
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
  P.ACTIVITY_EVERY = ACTIVITY_EVERY;
  P.createAskWiring = createAskWiring;
})();
