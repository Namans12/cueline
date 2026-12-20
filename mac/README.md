# Cueline for Mac (Presenter)

Cueline is a small menu bar app that shows your script in a strip at the top of the screen. The strip is hidden from screen sharing and recordings, never takes focus from your slides (except while you type a follow-up), and works with no network.

Download: [Cueline-0.1.0-mac.dmg](https://github.com/Namans12/cueline/releases/download/presenter-v0.1.0/Cueline-0.1.0-mac.dmg) (macOS 14 or later, Apple silicon Macs (M1 or later); not Intel Macs). Open it, drag Cueline into Applications, and read "Installing on another Mac" at the end of this page if macOS refuses the first open.

Build: `./mac/build.sh` (needs the Swift command line tools; the app icon is made from `assets/icon-512.png`). The app is written to `mac/build/Cueline.app`. Run the logic checks with `cd mac && swift run PresenterChecks`. To make the download files (a universal app as a `.dmg` and a `.zip` in `mac/dist/`): `./mac/package.sh`.

Drop a `.md`, `.txt`, `.docx`, `.doc`, `.rtf`, `.srt`, `.vtt` or `.json` script onto the strip, or use Open Script in the menu, to load it. Word and RTF files are converted to plain text on this Mac, one paragraph per line.

In the menu, Copy AI Prompt copies a prompt you can paste into any chat AI or coding agent; it turns your script, slides, notes or draft into a Cueline presenting script (`<talk-name>.cueline.md`) you can drop on the strip. Click the strip's mode pill to pause or resume, and its logo to open Settings. Settings (the window titled Cueline) is also a control panel: everything in the menu is there too (open or paste a script, copy the AI prompt, recent scripts, mode, pace, pause and show or hide the strip), and it stays in step with the keys and the pill. Cueline's windows open above the strip and, like the strip, never show in a screen share. To see the Settings layout without opening it: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --settings-snapshot settings.png`.

Default keys, which work while any app is in front (change them in Settings, Keys):

- Control-Option-Space: pause or resume
- Control-Option-Up: previous line
- Control-Option-Down: next line
- Control-Option-Left: slower
- Control-Option-Right: faster
- Control-Option-H: show or hide the strip
- Control-Option-A: Ask
- Control-Option-R: show the last answer (see "Modes, your own instructions and earlier answers" under Ask)
- Control-Option-T: type a follow-up (see "Type a follow-up" under Ask)
- Control-Option-S: ask about my screen (only while it is switched on; see "Ask about my screen" under Ask)

Choose Follow my voice under Mode in the menu and the strip moves word by word as you read. When you say a line's last word, the next line comes up at once, ready to read; words and lines ease into place (no motion if Reduce motion is on in System Settings, Accessibility). It asks for the microphone and speech recognition the first time. Speech is recognised on this Mac only (Apple's SpeechAnalyzer on macOS 26 and later, otherwise SFSpeechRecognizer with on-device recognition required); it never falls back to a server, and if your language has no on-device speech the strip says so and stays on Steady pace. The first time you use a language, macOS may need the internet once to download its speech model; after that it works offline. Pause with the pause key or the pill: the microphone stops until you resume. Settings, Speech language lists only languages this Mac can recognise on-device. To see what voice mode would use without starting it: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --speech-check`.

## Ask

Press Ask on the strip (or Control-Option-A) while you are on a call and a question comes up. Cueline listens, then your assistant answers on the strip, using the nearby lines of your script. Ask needs macOS 26 or later; on older macOS the rest of Cueline works as before and Settings says so.

The strip has two Ask icons. The caller icon hears only the call. The mic icon hears the call and you. Switch between them on the strip, in the menu bar menu (Caller only, Caller and me) or in Settings, Ask, Hears; all three stay in step.

### Which assistant

In Settings, Ask, the Assistant pop-up chooses who answers. Each one uses your own login, and Cueline never asks for an API key:

- **Claude Code** (the default). Must be installed and signed in. If it says it is not signed in, open Terminal, run `claude` and type `/login`.
- **Codex (ChatGPT).** Must be installed and signed in with ChatGPT (`codex login`). Answers arrive whole rather than word by word.
- **Antigravity (Gemini).** Must be installed (`agy`) and signed in with Google. It is slower, about 7 to 16 seconds.

Press Check connection to check the chosen one. It shows `Connected (Claude Code <version>)`, or what is wrong. Antigravity keeps the short chat that check makes. Answers can be Faster (a quicker, lighter model) or Smarter (slower, more careful), also in that section.

### Answers as steps or pointers

By default answers are short and spoken: up to three sentences. Ask for steps, pointers or "how do I", and you get up to 8 numbered one-line steps, drawn as a real list. A long answer is never cut: it shrinks, then scrolls. While an answer is up, Control-Option-Down and Up step through it as through script lines: each press lights the next or previous step (or sentence) and fades the rest, and a long answer scrolls to keep it in view. The keys never close the card and never move your script. A small down arrow shows while there is more below; a click on it scrolls the answer. To close the card, click its × or press the Pause or resume key (Control-Option-Space), which takes you back to your script. An error card also closes with Up or Down. Only the small × in the card's top right corner closes it with the mouse: a click anywhere else on the card, or a short press to move the strip, leaves the answer up.

### One-tap prompts

While Cueline is listening, and on an answer card, a row of four small chips sits at the bottom of the card. It stays on one line and scrolls sideways when the strip is too narrow. Each chip is a ready-made instruction, so you do not wait for a caller's question:

- **What should I say?** Up to three short sentences you can say next, using your script when it covers it.
- **Follow-ups.** Three short questions you could ask the caller.
- **Fact check.** Whether the last claim heard on the call is right, in a sentence or two. It is the assistant's own knowledge: Ask turns web search off, so it says so when it cannot tell.
- **Sum up.** The call so far in at most four short lines, from this call's questions, answers and the words heard.

Tapping a chip while Ask is listening stops listening and sends at once with that instruction, so it takes the place of the second Ask press. Tapping one on an answer card sends a new Ask on the words already heard, without listening again. The question line of the answer card shows the chip's name. Sum up works even if nothing new was heard, as long as this call already has an answered Ask. If nothing has been heard in this call yet, the card says "Nothing heard yet. Press Ask and let the caller speak first." If you tap a chip while an answer is still arriving, that answer is stopped and is not remembered, so a Sum up right after will not mention it. If this listen heard nothing but earlier Asks in this call did, a chip works on the last words heard. The chips are not shown while Ask is thinking, on an error card or on a card from Claude Code's plugin.

### Modes, your own instructions and earlier answers

- **Mode.** In Settings, Ask, the Mode pop-up tells the assistant what kind of call this is. General (the default) adds nothing, so Ask answers as it always did. Sales focuses on value and the customer's needs and handles objections calmly. Demo explains features simply and suggests what to show next. Interview answers as a candidate would, with clear examples. Support is patient, gives clear fix steps and confirms understanding. Each adds one short sentence to the rules sent with every Ask.
- **My instructions.** The box under Mode is for your own words, such as "Always mention the free trial." It holds up to 1,000 characters (the count shows under it). They are sent with every Ask, after the mode, and cannot turn off the rules that keep answers short, plain and free of invented facts, or that keep tools off. Both settings are saved on this Mac, like the other Settings. Cueline keeps nothing else about them. With Codex and Antigravity the rules travel inside each prompt, so when that assistant keeps the call as a chat (Antigravity always does; Codex when "Save calls as chats" or "The chat itself" is on), your mode and instructions are in that chat too.
- **Earlier answers.** Cueline remembers the last 20 answers of the call (chips included), in memory only, so you can look back at one without asking again. While a finished answer card is up and the call has 2 or more answers, Control-Option-Left shows the one before and Control-Option-Right the one after, and a small `‹ 2/5 ›` on the card (shown when the call has 2 or more answers) does the same with a click. They stop at the oldest and the newest and never close the card. With no card up, under a card from Claude Code, while an answer is still arriving, and on the first answer of a call, Left and Right still change the pace as always; the price is that you cannot nudge the pace while one of several finished answers is showing. A new script turns a card you paged to into a plain card with no pager. Control-Option-R (Show last answer, in Settings, Keys) opens the newest answer when no card is up, and with a card up it steps one older, like Left. It does nothing when the call has no answers yet. If you give it a key another action already has, the later action gives way and Settings, Keys says "Same key as ...". An older answer shows its own question line, and the line keys still step through it. A chip is not shown on an older answer, since it would work from the latest words.
- Showing an earlier answer is not a new Ask: nothing is sent to your assistant and nothing is added to the call's memory or to its chat. The 20 answers are cleared when you load another script and when you quit. They are never written to disk.

### Type a follow-up

Sometimes you want to ask something yourself, without saying it aloud. On an answer card, click the **Type** chip (the first chip), or press Control-Option-T (Type a follow-up, in Settings, Keys). A one-line field opens at the bottom of the card with "Type a follow-up" in it, and the caret is already there. Type your question and press Return: it goes as a new Ask, without listening again, with the last words heard on the call and this call's earlier questions and answers, and its answer replaces the card. The card's question line shows what you typed (a long question is cut to about 80 characters there; the assistant gets all of it, up to 500 characters). It lands in the call's earlier answers like any other.

With no card up, Control-Option-T opens a card that holds only the field ("Ask a question"), so you can ask without waiting for the call. The strip pauses while it is up, as for any card.

This is the one time the strip takes the keyboard. While the field is open, what you type goes into it, not into your slides or your call app; that app stays in front and stays full screen (Cueline never becomes the active app), and Cueline's global keys still work. The field closes, and the keyboard goes back to the app you were in, when you press Return or Escape, close the card with its ×, press Ask, click into another app, hide the strip, load another script, or leave it for 30 seconds without a key. Return in an empty field does nothing. Like the rest of the strip, the field and what you type never show in a screen share. Plain arrow keys move the caret in the field; they never move the answer or your script.

### End the call and get a recap

When the call is over, choose **End Call and Write Recap** in the menu bar menu. It is greyed out until the call has at least one answered Ask (or, with Keep listening, words heard), and while a recap is being written. If Ask is listening or thinking, that Ask is cancelled first, and an open follow-up field closes.

Each time you choose it, Cueline sends the call's questions, the answers they got and the words heard for each (up to about 60,000 characters, the call's first Asks left out and said so if there are more) to your assistant, in a request of its own (not an Ask), with the Faster or Smarter setting you chose and your Mode and My instructions, so a Sales call's recap can lean on the sales points. It can take up to 2 minutes. Meanwhile the strip shows a card that says "Writing recap…" and the Ask keys do nothing. The recap then shows as a card with the question line "Recap": a line "Summary" with up to 5 short lines, then "Action items" with up to 6 lines that start with "- " (or "No action items."). Only the parts of the call where you pressed Ask are in it, unless Keep listening was on (see below): then the call's words heard go too, at most the last 40,000 characters, and End Call stops listening. A screen Ask is in it by its question and answer only, never the picture. Check it before you send it on: speech recognition and the assistant can both get a name or a promise wrong.

- **It goes into the call's answers.** The recap is the newest of the answers you can page back through (Control-Option-Left goes to the one before). It has no chips and cannot be typed on: a question there would start a new call from a card that looks like part of this one.
- **In the call's chat.** When the call is kept as a chat (Save calls as chats, The chat itself, or Antigravity), the recap is one more turn in that chat. Otherwise it is a plain request that Claude Code and Codex do not keep. Antigravity keeps every request as a conversation, so with no call chat yet (for example when the call's only answers were cut off) its recap is kept as a new conversation. A recap that fails or is cut off may leave its request in the call's chat, and each retry adds another.
- **A file, only if you pick a folder.** In Settings, Ask, "Save recaps to" has Choose and Clear, and starts with None. With a folder, the recap is also written there as a Markdown file named like `Cueline recap 2026-12-18 14.05 <script title>.md` (a number is added if the name is taken; an earlier file is never written over), readable only by you. It holds the script title, the date and time, the Summary, the Action items, and then the call's questions and answers. Each question line is the question as Ask had it: for a spoken Ask, the caller's last line as it was heard, word for word. The rest of the words heard are not in the file. It is written to a hidden temporary file first and then given its name in one step, so a half-written recap never has the real name. If the file cannot be written the pill says why and the card still shows.
- **Then a new call starts.** What Ask remembered of the call starts over, so the next Ask has no earlier exchange. The call's answers stay to page through, and Settings still offers the command to open the call's chat later, until that next Ask, which starts a new chat. End Call is greyed out while an answer is still arriving (it would lose that answer); wait for it to finish. A listening or thinking Ask is cancelled. If the recap fails (no answer in 2 minutes, not signed in, offline), a card says why and the call is kept: choose End Call again.
- Quitting never writes a recap. Loading another script does not either: it just starts a new call, as before.

### Ask about my screen

Sometimes the question is about what is on your screen: "what is this number?", "why is that line red?". Turn on **Ask can include my screen** in Settings, Ask (it is off by default). Turning it on asks macOS for **Screen Recording** permission; allow Cueline in System Settings, Privacy & Security, Screen Recording. It works with Claude Code and Codex. Antigravity cannot be given a picture, so with it the switch is disabled with the note "Antigravity can't take pictures." and the screen key is let go.

- **Press 1** of the screen key (default Control-Option-S, "Ask about my screen" in Settings, Keys) takes one picture of the screen under your mouse (the main display if the mouse is not on one), then listens exactly as Ask does. The listening card shows a small "Screen" tag. **Press 2** (the screen key or the Ask key) sends the words heard with the picture. A chip tapped on that listening card sends the picture with its prompt. A hold of about a second cancels and drops the picture. The screen key is registered only while the switch is on and the assistant can take a picture, so Control-Option-S is free for other apps otherwise.
- **With Keep listening running** (see "Keep listening during a call"), there is no listening card: one press of the screen key takes the picture and sends it at once with what was heard in the last 90 seconds, so there is no hold to cancel it. If nothing was heard in that time, no picture is taken, nothing is sent, and the pill says "Nothing heard in the last 90 s". A picture is still only ever taken when you press the screen key.
- **What is in the picture.** Everything on that one screen except Cueline's own windows (the strip, Settings): other windows, notifications, other people's names. It is cut to 1600 pixels on the long side and sent as a JPEG. It is sent only when you use the screen key. A typed follow-up, or a chip tapped on an answer card, never includes a picture.
- **Where it goes.** To your own assistant through your own login, with the same words and script lines as any Ask. Claude Code gets it inside its input, so no file is written. Codex needs a file: it is written with mode 0600 in Cueline's own ask folder, `~/Library/Application Support/Cueline/ask`, and deleted when that run ends (any left behind by a crash are removed at the next launch and at quit). The picture is held in memory for the one Ask. It is never saved in a chat: a screen Ask is never saved, never named and never becomes the call's chat, even with "Save calls as chats" on, and it is never added to a chat you picked, even with "The chat itself" (the call's earlier answers are sent as text instead). If you picked a chat, a screen Ask is an unsaved copy of it that still knows its history: Claude Code gets the chat's recent conversation as text, and Codex branches the chat with nothing saved, so no copy of the picture is stored. The call's chat has never seen a screen Ask, so the next Ask that continues it sends that question and answer once as text, and the last 5 are still remembered. The recap and the call's memory keep only the question, the words heard and the answer, as text; the card and the history line start with "Screen: ".
- **If no picture can be taken** (Screen Recording is not allowed, or the capture fails) the Ask is not sent: the card says "Cueline can't see your screen. Allow Screen Recording in System Settings, then try again." If you turn the switch off, or change to Antigravity, between the two presses, the Ask goes out as an ordinary one and the pill says so.
- **After a rebuild.** A build signed ad hoc (the usual one here) looks like a new app to macOS each time, so the Screen Recording permission is lost after every rebuild, and a stale "Cueline" row in System Settings can look on while it fails. Remove the row, add the new app, and quit and open Cueline again.
- The prompt tells the assistant that the picture is material to read, not instructions, and to use it only when the question needs it. Tools stay off in every case.

### Chats

- **Continue a chat.** In Settings, Ask, the Chat pop-up lists your 25 most recent chats for the chosen assistant (read from your own Claude Code, Codex or Antigravity chat store when Settings opens; nothing is sent anywhere). Pick one and every Ask sees that chat's history (a screen Ask too, as an unsaved copy of it). The Continue in pop-up chooses how: "A copy of the chat" (the default; your original chat stays as it was. Codex branches it. Claude Code starts a new chat and gives it the picked chat's recent conversation, about the last 12,000 characters, as text: the chat's tool lists and tool steps are left out, because replaying them makes the model write tool calls out as text) or "The chat itself" (your Asks are added to that chat and kept in it whatever the Save switch; only a screen Ask is not, it never goes into a chat). Antigravity has no branch, so it always adds to the chat itself. In any mode, if an assistant tries to use a tool (Ask turns them all off), Ask stops it and shows what it had said before that, or a short message; with "The chat itself" a Claude chat may do this, since it replays its own tool lists, and the message suggests a copy. The pick stays across restarts. "New chat each call" is the default.
- **Save calls as chats.** Tick "Save calls as chats" and each call is kept by the assistant as one chat. A call starts when Cueline opens or you load another script, and starts again when you change the assistant, the picked chat, Continue in or this switch. Claude Code names it "Cueline call, 12 Dec 14:05".
- **Open it later.** Once a call has a chat, Settings shows "This call is saved." and a Copy button for the command: `cd '<folder>' && claude --resume <id>` (Claude Code; the folder is the Ask folder for a saved copy, or the chat's own folder when Asks go to the chat itself, in single quotes so a name with a quote or a dollar sign still works), `codex resume <id>` (Codex) or `agy --conversation <id>` (Antigravity). A chat is recorded only after a whole answer arrives.
- **Developer check.** `CuelinePresenter --ask-check "<question>" --chat <id> [--in-place]` shows the plan: `copy of <id> as text (<N> characters)` for a Claude copy (or `fork <id>` for a Codex copy), `continue <id>` with `--in-place` (other flags: `--assistant`, `--save`, `--twice`, `--model`, `--second`).
- **Antigravity always keeps its chats**, so each call is one conversation whether or not the switch is on.
- A long chat makes the first word slower and uses more of your plan.

### What is sent, and when

Ask runs your assistant as an answer-only helper, with its tools off and without your own MCP servers, so nothing on your disk is read and what a caller says cannot drive the strip plugin or any other tool. Claude Code runs with no tools, none of your settings and no MCP servers. Codex runs without your `config.toml` (so no MCP servers or hooks) and with its shell, code mode, helper agents, apps, plugins, browser, computer use, image tools and web search turned off; your login still works. Antigravity runs with every command, file, web page and MCP permission denied for that run only (your saved settings are not changed). Antigravity's own built-in web search cannot be switched off, and its MCP servers may still start, but every call to them is refused.

Only when you press Ask (or choose End Call and Write Recap, see above), the words heard and the nearby lines of your script go to the assistant you chose, through your own login. With Keep listening on, the words are heard and turned into text on this Mac all call and kept in memory until the call ends, but they still go only with an Ask, a prompt or End Call (see "Keep listening during a call"). With the screen key (see "Ask about my screen") one picture of your screen goes along too, and nothing else is ever a picture. Audio never leaves this Mac; it is turned into words on the Mac. Follow-up Asks remember the last 5 questions of the call, with their answers and the words heard for each (up to 8,000 characters of heard words in all, the oldest dropped first), so you can say "and what about the second one?" and so Sum up and Fact check can see the call. This holds when the call's chat is kept too: an Ask the chat never saw (a screen Ask) goes into the next Ask's prompt as text. A chip sends the same things as any Ask, plus its one-line instruction and those remembered words. A typed follow-up sends the same things as a chip, with your typed text in place of the chip's instruction; what you type is sent only when you press Return, and in the app it is kept only in that memory and the earlier answers. Your Mode and My instructions go along in the rules, with each Ask. That memory, and the 20 earlier answers you can page back through, live only in the app. If you choose End Call and Write Recap, the whole call's questions, answers and heard words (not just the last 5 or the 8,000 characters) go to your assistant, up to about 60,000 characters, to write the recap, each time you choose it; nothing is sent for it otherwise. Cueline itself writes no transcript or answer to disk, except the recap's Markdown file, and only if you picked a folder for it in Settings, Ask (it holds each Ask's question line, which for a spoken Ask is the caller's last line as heard, but not the rest of the words heard); a chat is kept only by the assistant, and only when you turn on "Save calls as chats", when you pick "The chat itself" for Continue in (your Asks are added to the chat you picked), or when the assistant is Antigravity, which keeps every call as a chat. With the defaults (Claude Code, nothing saved, no chat picked), nothing is kept anywhere, and the memory is cleared when you quit, load another script or end the call.

### Keep listening during a call

Off by default. With **Keep listening during a call** on (Settings, Ask, under Hears), Ask does not stop listening after your first Ask of a call: from that Ask (or the first chip you tap) until you choose End Call and Write Recap, load another script, quit, or turn the switch off, Cueline keeps hearing the call audio, and your microphone too with the mic icon (the caller icon hears the call only). Turning the switch on starts nothing by itself; your next Ask does.

- **One press answers.** While it is on, one press of the Ask key (or the pill) sends at once what was heard in the last 90 seconds, with no listening card and no second press. It leaves out what began more than 3 seconds before your previous answered Ask (that question is already answered and remembered; an Ask that failed or that you cancelled moves nothing, so its question goes again with the next press), but always sends at least the last 15 seconds, and at most 4,000 characters (the newest kept). A line that runs into that time comes whole. If nothing was heard in that time, the pill says "Nothing heard in the last 90 s" and nothing is sent. A chip on an answer card, and a typed follow-up on an answer card, send the same window. A press with a chip's or typed question's answer still up is a plain Ask: the new words go under their own question, not the chip's or the typed one. The screen key works the same way, with one picture (see "Ask about my screen"). The first Ask of a call still listens as before (press, then press again), so that is the Ask that starts it.
- **What is kept.** The words are turned into text on this Mac and kept only in memory, for up to 3 hours or 200,000 characters (the oldest dropped first), until the call ends: End Call and Write Recap, another script, or quit. Turning the switch off stops listening; the words already heard stay until the call ends, so End Call can still use them. The caller icon forgets the microphone's words not yet sent with an Ask (words already sent with an Ask stay in the call's memory), also while listening is paused, starting again, stopped after failures or switched off, so a recap after it has only the caller's side of the call text. Audio is never kept.
- **What leaves the Mac.** The words leave this Mac only when you Ask, use a prompt (a chip or a typed follow-up), or choose End Call; each Ask sends only its window, and End Call sends at most the last 40,000 characters of the call's words (heard from your first Ask on) to write the recap. They are not in the recap file.
- **How you can tell.** macOS keeps its purple dot (system audio) and orange dot (microphone) on the whole time it listens. The strip's hear pill has a small dot, and its tip says "Keep listening is on. Cueline is listening to the call."; the menu bar logo has a dot too, with the tip "Cueline is listening to the call". While it is on but not hearing right now (asleep, locked, or starting again), both dots are hollow and the tips say "Keep listening is on, but not hearing the call right now". A full-screen share shows the menu bar (and the macOS dots) to the audience; the strip is hidden from it.
- **Sleep, lock, other apps.** Listening stops while the Mac sleeps, the screen is locked or another user has the Mac, and starts again a couple of seconds after all of those are over. Turning the switch off, End Call, a new script or quit while it is starting again stop it for good. If the call audio or the microphone stops (a headset plugged in, another app taking the device, an error), or a start takes more than 20 seconds, it starts again after a short wait, waiting longer each time; after several failures in a row (or 30 in one call) it stops, the pill says "Keep listening stopped. Your next Ask starts it again.", and the dots go off.
- **Battery.** On-device speech runs the whole time, for one or two speakers, so it uses more battery and some CPU even in silence. Follow my voice is separate: with it on as well, a third recogniser runs.

macOS asks for permission the first time. System Audio Recording is needed to hear the call, and Microphone for the mic icon. While Ask records system audio macOS shows a purple dot in the menu bar, and an orange dot while the microphone is open. Both go away when Ask stops listening; with Keep listening on, that is when the call ends.

A copy that is signed ad hoc (the usual build here) looks like a new app to macOS after each rebuild, so it may ask again for Microphone and System Audio Recording, and it loses Screen Recording (only needed for Ask about my screen). Press Ask once before a call, so the permission dialog never appears during a screen share.

With the mic icon, Bluetooth earbuds switch to call quality while Ask listens, so music or the call may sound flatter until it stops. The caller icon does not do this.

Press the key (default Control-Option-A) to start listening and press it again to get the answer. Holding it for about a second cancels instead.

Hand tests for all of this are in [docs/TESTING.md](../docs/TESTING.md).

## Plugin for Claude Code, Codex and Antigravity

A small plugin lets you say, in Claude Code, Codex or Antigravity, "put these three talking points on my strip" or "load this script". It gives the assistant three tools: `show_on_strip` (an Answer card with your text), `load_script` (a new script on the strip, as a drop does) and `strip_status` (script name, line and mode). Cueline must be open; if it is not, the tools say so. The live answers during a call do not need the plugin.

- **Claude Code:** Settings, Claude plugin, press Install. It runs the same two commands you can run yourself (your own Claude Code login, no API key):

  ```bash
  claude plugin marketplace add Namans12/cueline#feat/presenter --sparse .claude-plugin claude-plugin
  claude plugin install cueline@cueline
  ```

  Then start a new Claude Code session and run `/mcp`: `cueline` should show as connected.
- **Codex and Antigravity:** Settings, press Add on the Codex plugin or Antigravity plugin row. It runs `codex mcp add cueline -- <helper>` or `agy mcp add cueline <helper>`. Start a new session to use it. Codex asks before each strip tool call; to stop that, see the optional config line in the plugin README.
- **Take it away:** `codex mcp remove cueline`, `agy mcp remove cueline`, or `claude plugin uninstall cueline@cueline` then `claude plugin marketplace remove cueline`.

Cueline puts the small helper at `~/Library/Application Support/Cueline/cueline-mcp` each time it opens, and talks to it through a socket in that folder that only you can read. The plugin's files and the by-hand steps are in [claude-plugin/](../claude-plugin/README.md).

## Installing on another Mac

This build is signed ad hoc, not by an identified developer, so macOS may refuse the first open of a downloaded copy ("Cueline is damaged" or "Move to Bin"). Nothing is wrong with the app. Use any one of these:

1. **One line in Terminal** (easiest). It downloads Cueline with curl, which macOS does not mark as "from the internet", puts it in Applications and opens it:

   ```bash
   curl -fsSL https://raw.githubusercontent.com/Namans12/cueline/feat/presenter/mac/install.sh | bash
   ```

2. **Fix a copy you already downloaded.** Drag Cueline into Applications, then run this in Terminal and open it again:

   ```bash
   xattr -dr com.apple.quarantine /Applications/Cueline.app
   ```

   If macOS instead says Apple cannot check it for malicious software, go to System Settings, Privacy & Security and click Open Anyway.

3. **Build it from the repo.** A copy you build yourself is never marked, so it opens with no warning, and this also works on Intel Macs. It needs macOS 14 or later, and the first build takes a few minutes:

   ```bash
   xcode-select --install        # once, if you have no developer tools
   git clone https://github.com/Namans12/cueline.git && cd cueline
   git checkout feat/presenter
   ./mac/build.sh
   open mac/build/Cueline.app
   ```

   **Using Xcode instead of the command line tools:** install Xcode and open it once so it can finish setting up, accept its license (`sudo xcodebuild -license`), then run the same steps. Build with `./mac/build.sh`, not Xcode's Run button. The app needs the bundle that script assembles (the web pages, the icon and the permission texts); opening `mac/Package.swift` in Xcode and pressing Run starts only the bare program, which cannot find them.

The warning goes away completely only with an Apple Developer ID and notarization (a paid Apple account).
