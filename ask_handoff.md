# Ask Claude: handoff and open questions (6 Dec 2026)

This file is for the next agent working on Cueline Presenter's "Ask Claude during a call" feature, on the Mac or on Windows. Read it first. It has three parts:

1. Where things stand.
2. The user's last question and the full answer to it, kept exactly as written.
3. The questions to ask the user before building anything more.

## 1. Where things stand

- **Repository:** `https://github.com/Namans12/cueline`, branch `feat/presenter`. On the Mac, the clone lives at `/Users/naman/cueline`.
- **Ask Claude:**
  - Phase 1 is Ask on the Mac. Phase 2 is the Claude Code plugin.
  - Both are built, reviewed and pushed.
  - Spec: `docs/superpowers/specs/2026-12-05-cueline-ask-claude-design.md`, including its "As built" section.
  - Plan: `docs/superpowers/plans/2026-12-05-cueline-ask-claude.md`.
- **Build and run the Mac app:**
  - Build: `./mac/build.sh`. It writes `mac/build/Cueline.app`.
  - Run: `open mac/build/Cueline.app`.
  - Self-check: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --self-check`.
- **Checks:**
  - `cd mac && swift run PresenterChecks`, which gives 113 ok.
  - `for f in tests/*.test.js; do node "$f"; done`.
- **Windows:** `windows_prompt.md` is the prompt for the Windows agent. It covers catching up with the Mac and building Ask Claude and the plugin.
- **Done on 6 Dec:**
  - Rebuild and bundle self-check (hidden from capture).
  - Signatures.
  - A real Ask: about 1 s to the first word.
  - A plugin round trip with the running app.
  - Settings now scrolls when the window is shorter than its contents.
- **Not done:**
  - The user's 15 hand tests, listed in full in the appendix at the end of this file.
  - The real plugin Install, which waits for the user's yes.
  - Answer formatting.
  - Chat history.

## 2. The user's last question and the answer, exactly as written

### The user asked

> Yes, rebuild. Also, some of the things that I wanted is, can you share me the details of which Claude code it's connected to, and whether me asking any questions or anything, it's storing them in a chat so I can continue with them in Claude code or not. And if it can pick up from an existing chart, so if I have done a chart somewhere in Claude code and I want that chart's information or history, so that whenever I ask questions, it refers to that and it has all the history so it can answer questions accordingly. So, are all these things done and everything? Don't start anything, just give me answers to that so then I can eventually have it picked up accordingly whenever I want. And also, if you can do check whether everything has been pushed properly to branch and everything is done after you're done with your rebuilding and everything. So I have the rebuilding application and all those things, and a prompt for Windows with all the things from previous and now. So the Windows app can also pick it up and start with this accordingly. And also, one of the things I noticed is that when I asked it to give information, it's just giving a limited lines for any question, and when I asked it to give me that steps in pointers, it was not able to do that. So can you look into that also, and check for the formatting? If, let's say, ask something and if I want those things in pointers, let's say steps to open some particular thing in cloud, or just having fast information at my fingertips. Let's say I want to check the management access for Azure resource groups. So, I just speak and it listens and gives me answers and pointers and all. So, accordingly, if those things can be done, just check into it if it's doing it. And if not, what's the proposed solution for that? Don't start with any development. I just need you to do the rebuilding and that. And then eventually just get it handled accordingly.

### The answer

(The repo then lived at `/Users/naman/Documents/ChatGPT/cueline`. It has since moved to `/Users/naman/cueline`.)

The app is rebuilt and running, and everything is pushed. Answer formatting and chat history are not built yet; what each would take is below. I haven't started on either.

**Rebuild and checks**
- **Rebuilt and relaunched:** the self-check confirms the strip and Settings are hidden from screen share, and the app and its plugin helper are signed correctly.
- **Real Ask:** an Ask through your Claude Code started answering in about 1 second and finished in about 2 seconds.
- **Plugin round trip:** Claude Code read the strip's status from the running app and put a test card on your strip. The card says "Plugin check: hello from Claude Code"; just close it.
- **Pushed:** `feat/presenter` on GitHub matches your Mac exactly, ending at `441228d`.

**Which Claude Code it uses:** your own install at `~/.local/bin/claude`, version 2.1.292, signed in as you. Faster uses the Haiku model and Smarter uses Sonnet. Settings → Connect to Claude shows the version.

**Are your Asks saved as chats?** No. Cueline runs Claude Code with a flag that tells it not to save the session, so nothing shows up in Claude Code's history and you can't continue it there. Within one session of the app, follow-up questions see the last 5 questions and answers. That memory is cleared when you quit or load a new script.

**Can it start from an existing Claude Code chat?** No, that isn't built. Claude Code does support it:
- **Continue an existing chat:** in Settings, you'd pick one of your Claude Code chats. Each Ask would then run as a branch of that chat, so it sees all its history and your original chat stays unchanged.
- **Save Asks as a chat:** a "Save this call as a chat" switch would name each call's chat (for example "Cueline call, 6 Dec"), so you can open it later with `claude --resume`.
- **Things to check first:** a long chat makes the first word slower and uses more of your Claude usage. Chats are also tied to the folder they started in, so continuing one from another project needs a quick test.

**Pointers and short answers:** I reproduced what you saw. Asked for Azure resource-group access "as pointers", it gave one paragraph and spent its first sentence saying it had no script. There are three causes:
1. **The instructions to Claude** say "at most 3 short sentences… no lists, no headings and no formatting". I wrote it that way so answers were easy to read aloud, but it rules out steps.
2. **The answer card** shows plain text only. A list would show as one run-on block.
3. **The strip has a fixed height.** A long answer shrinks, then gets cut off with "…".

Here's what I'd do:
- **Change the instructions to Claude:** short spoken answers by default. When you ask for steps or pointers, or ask how to do something, it would give up to about 8 numbered steps, one line each. It would also drop the "I don't have your script" opener.
- **Show real lists on the card:** numbered steps and bullets would be drawn as a proper list.
- **No more "…":** while an answer is up, your existing back-a-line and forward-a-line keys (Control-Option-Up and Down) would scroll it.
- **Optionally, an answer style setting:** Spoken, Pointers or Auto.

**Windows prompt:** it's in [windows_prompt.md](windows_prompt.md), committed and pushed. Paste everything below its line into Claude Code on the Windows PC. It tells the Windows agent to:
1. bring over the three Mac changes made after Windows 0.1.0 (Settings dropdowns hidden from share, the Paper and Glass pill, the Glass fade);
2. build Ask Claude to match the Mac, file by file;
3. build the Claude Code plugin.

It also says to include formatting and chat history if those land on the Mac first.

**Still waiting on you:**
- the 15 hand tests on this new build;
- the extra Bluetooth check: with Follow my voice on, the mic icon and your Buds, do two Asks in a row and check that voice following picks up again;
- your yes for the plugin Install.

The plugin is already proven working with the app; Install just makes it permanent in your Claude Code.

## 3. Questions to ask the user before building more

Ask these one at a time, in this order. Each answer changes what gets built. Recommendations are marked; the user decides.

1. **Pointers and longer answers: build this first?**
   - (Recommended) Yes: build it.
   - Not now.

   It covers three pieces:
   - Claude's rules change to short spoken answers by default, and up to about 8 numbered one-line steps when asked for steps or pointers, or asked how to do something. The "I don't have your script" opener goes.
   - The card draws real numbered and bulleted lists.
   - Control-Option-Up and Down scroll a long answer instead of cutting it with "…".

2. **Answer style:**
   - (Recommended) Auto: Claude picks spoken or pointers from the question.
   - Add a Settings choice: Spoken, Pointers or Auto.
   - Always pointers.

3. **How many lines may an answer use?**
   - (Recommended) About 8 steps, scrollable.
   - Up to the strip's height only.
   - No limit, scroll everything.

   A follow-up for this question: should Smarter (Sonnet) allow longer answers than Faster (Haiku)?

4. **Chat history: which one, if any?**
   - Save each call as a named Claude Code chat (for example "Cueline call, 6 Dec") that the user can open later with `claude --resume`.
   - Let the user pick an existing Claude Code chat in Settings, so every Ask runs as a branch of it with its full history. The original chat stays unchanged (`--resume <id> --fork-session`).
   - Both.
   - Neither: keep today's behaviour, which is the last 5 exchanges in memory only, with nothing saved.

   Tell them before they choose:
   - A long chat makes the first word slower and uses more of their Claude usage.
   - Saving means the heard call text is stored on disk by Claude Code.
   - Chats belong to the folder they started in, so continuing a chat from another project needs a quick test first.

5. **If they pick an existing chat: where should the picker live?**
   - (Recommended) A list of recent Claude Code chats in Settings, Ask section.
   - Paste a session id.

   A follow-up for this question: should the chosen chat stay chosen across app restarts?

6. **Plugin install:** may the agent run Install on the Mac now? It runs:

   ```bash
   claude plugin marketplace add Namans12/cueline#feat/presenter --json --sparse .claude-plugin claude-plugin
   ```

   ```bash
   claude plugin install cueline@cueline --json
   ```

   It adds the plugin to the user's Claude Code at user scope. To undo it, run `claude plugin uninstall cueline@cueline`, then `claude plugin marketplace remove cueline`.

7. **Old test file in git history:** the first commit (`d6b4c48`) on the public branch contains a test file with the user's Claude Code skill and plugin names, session ids and org overage setting. It holds no passwords, tokens, email or real paths. The current version is trimmed.
   - (Recommended) Leave the history alone.
   - Rewrite the history and force-push to scrub it.

8. **Hand tests:** has the user run the 15 hand tests and the Bluetooth check on the latest build? If not, offer to walk through them one at a time. Their outline:
   1. a real Teams call on speakers;
   2. the same call on headphones;
   3. the caller icon;
   4. first-run permissions;
   5. hidden in a share and a recording;
   6. hold to cancel while listening;
   7. nothing heard;
   8. a follow-up;
   9. a general question;
   10. Faster and Smarter;
   11. Claude Code signed out;
   12. Wi-Fi off;
   13. a paused strip stays paused;
   14. the plugin from Claude Code;
   15. older macOS.

   Bluetooth check: Follow my voice on, the mic icon and the Buds, two Asks in a row, then check that voice following picks up again.

9. **Merge:** when the hand tests pass, should `feat/presenter` be merged into `main`? At merge time, change the marketplace source from `Namans12/cueline#feat/presenter` to `Namans12/cueline` in five lines across four files:
   - `mac/Sources/PresenterCore/PluginInstall.swift`;
   - two lines in `mac/Sources/PresenterChecks/PluginInstallChecks.swift`;
   - `mac/README.md`;
   - `claude-plugin/README.md`, also removing its merge note.

   Then rerun PresenterChecks. Also grep the repo for `feat/presenter`.

10. **Windows:** has the Windows agent been given `windows_prompt.md`? Should formatting and chat history be built on the Mac first, so Windows copies them in one go?

## Appendix: the 15 hand tests, in full


Do these with the latest build (`./mac/build.sh`, then open it). Keep the strip on a script.

1. Real Teams call, speakers: join a call with a second person on your Mac, speakers on, mic icon chosen (the default, "caller and me"). Press Ask (the pill, or Control-Option-A) once: a listening card appears. Have them ask a question about your script, then press Ask again to send (or wait: it sends by itself after 60 s). The card should then show the question line and a streamed answer within a few seconds.
2. Same call with headphones (wired or Bluetooth): ask again (press Ask, have them speak, press Ask again to send). The answer should still come, and the call should sound the same to you and to them. Plugging in or connecting the headphones mid-call should not crash the app.
3. Switch to the caller icon (the other hearing pill): press Ask, have them speak, press Ask again to send. Only the caller's words appear in the question. The microphone indicator should not light for Ask. Switching to the caller icon while it is listening should close the mic at once.
4. Check the first-run permissions: macOS may ask for the microphone and System Audio Recording once each. Allow them. After a rebuild macOS asks again (a known ad hoc signing limit).
5. Hidden from capture: start a screen share (Teams, or QuickTime screen recording) and press Ask. The pills, listening card, answer card and the Settings Ask section must not appear in the shared screen or the recording, and the strip must never take focus from the app you are in.
6. Cancel by holding: press Ask to start listening, then hold the Ask key for about 1 s while it is listening. The card should vanish and nothing is sent. (From idle, a long hold just starts listening, and holding while the answer is being fetched does not cancel.) The Cancel link on the card also cancels. A quick press should still start or send as usual.
7. No words: press Ask in a silent room and wait about 10 s: the listening card should say "Nothing from the call yet". Then press Ask a second time with still nothing heard: nothing is sent, and the word "Nothing heard" shows briefly in the Ask pill on the strip (not on a card).
8. Follow-ups: ask a question (press Ask, speak or have them speak, press Ask again to send), then a short follow-up that only makes sense with the first ("and when is that?"). The answer should use the first exchange. Quit and reopen: that memory is gone.
9. General question: press Ask, say or have them say something your script does not cover ("what is the full form of NASA"), and press Ask again to send. You should get an answer, possibly starting "Not in your script:", and never invented facts about your own company.
10. Faster and Smarter: in Settings, Ask section, switch the model, then ask the same question under each (press, speak, press again). Faster should answer quicker; Smarter should still work.
11. Claude Code signed out: sign out in Claude Code (or run `claude /logout`), press Ask. The card should say Claude Code is not signed in and to open it once and sign in. Sign in again and ask once more to confirm recovery.
12. Wi-Fi off: turn Wi-Fi off, press Ask. You should see a plain error card (no crash), and the strip must keep scrolling and following your voice as before. Turn Wi-Fi on and Ask works again.
13. Pace and voice: with steady pace paused, press Ask and close the card. The strip should still be paused. With Follow my voice on, it should resume after the card closes.
14. The plugin from Claude Code: in Settings, press Install for the Claude Code plugin (or run the command in `claude-plugin/README.md` yourself; it uses the `feat/presenter` branch until merged). In Claude Code, ask it to use the cueline tools while the app is running: show a short text on the strip, load a small markdown script, and report the strip status. The text should appear as a card on the strip, the script should replace the current one, and the status should name the script and line. With the app quit, it should say Cueline is not running. (There is no tool to read the script back.)
15. Older macOS (if you have access): on macOS 14 or 15 the Ask and hearing pills and the Ask Settings section should be absent, with Settings saying "Ask needs macOS 26 or later", and the strip should work as before.

