# Hand tests for Ask: pointers, chats and assistants

These are your own checks for what was added on 12 Dec 2026. Do them on the latest build (`./mac/build.sh`, then open `mac/build/Cueline.app`). Keep the strip on a script. They take about 30 minutes. Do them in order: check 1 unlocks checks 5 and 6.

The older 15 hand tests (a real Teams call, hiding in a share and so on) are in the appendix of `ask_handoff.md`. They are still open.

A few words used below:

- Settings is the window you open by clicking the Cueline logo on the strip.
- Ask is the pill on the strip, or Control-Option-A. Press it once to listen and again to send.
- A "call" is everything you Ask between launching Cueline (or loading a new script) and the next time that happens.

## 1. Sign Claude Code back in

Claude Code's login on this Mac has expired, so Ask through Claude shows "Claude Code is not signed in. Open Terminal, run claude and type /login."

Do:
1. Open Terminal. Run `claude`.
2. Type `/login` and finish the sign-in in the browser. Then type `/exit`.
3. Run `claude -p "Reply OK"`.

You should see: `OK` printed in Terminal. Then in Settings, Ask, set Assistant to Claude Code and press Check connection. It says "Connected (Claude Code 2.1.292)" or a newer number.

Note: the Claude paths for continuing a chat and saving a call have only been checked on paper. Checks 5 and 6 are the first real runs. Tell the next agent if they fail.

## 2. The plugin in Claude Code

The plugin is already installed here (`cueline@cueline`). Cueline must be open.

Do: start a new Claude Code session. Type: `Use the cueline tools: show 'Hello from Claude' on my strip, then load a script called plugin-test.md that says 'First line. Second line.', then tell me the strip status.`

You should see:
- a card on the strip that says "Hello from Claude";
- the card goes by itself when the script loads (you do not click it away), and the strip now shows "First line. Second line.";
- Claude's reply naming plugin-test.md and a line number, as in "plugin-test.md, line 1 of 2, Steady pace, playing".

Then quit Cueline (menu bar icon, Quit) and ask Claude Code for the strip status again.

You should see: it says Cueline is not running. Open Cueline again before the next check. Reload your real script after this (the test one replaced it).

## 3. The plugin in Codex and in Antigravity

Do:
1. In Settings, Ask, find the "Codex plugin" row. Its status should say "Added. Start a new Codex session to use it." (It was added on this Mac. If it says "Not added", press Add.) Do the same for the "Antigravity plugin" row.
2. Start a new Codex session in Terminal with `codex`. Type: `Use the cueline tools: show 'Hello from Codex' on my strip, then tell me the strip status.`
3. Codex asks before it runs each tool. Approve each one.
4. Start Antigravity with `agy` and type: `Use the cueline tools: show 'Hello from Antigravity' on my strip, then tell me the strip status.`

You should see: in each case a card with that text on the strip, and a reply that names your script and its line. Then, for each assistant, quit Cueline and ask only: `Use the cueline tools to tell me the strip status.` It should say Cueline is not running. Open Cueline again.

To stop Codex asking each time, see the optional config line in `claude-plugin/README.md`.

## 4. Pointers: steps as a list

Do:
1. Open Cueline with a script on the strip. In Settings, Ask, set Assistant to Codex (it works without Claude). Leave Chat on "New chat each call".
2. Press Ask, say "What are the steps to check access on an Azure resource group?", and press Ask again.
3. When the answer is up, press Control-Option-Down.
4. Keep pressing Control-Option-Down.

You should see:
- the answer as a numbered list, with one short line per step (up to 8), not one big paragraph;
- no `**` or `#` marks in the text;
- each press lights the next step, like the script's current line, while the other steps fade back; Control-Option-Up goes back a step;
- if the list is longer than the card, it scrolls to keep the lit step in view, and a small down arrow shows while there is more below;
- past the last or first step the keys do nothing: they never close the card, and the script line counter does not move;
- a click on that down arrow scrolls the list and does not close the card; a click on the answer or the question does nothing;
- the × in the top right corner closes the card, and so does the Pause or resume key (Control-Option-Space), which takes you back to your script.

Then Ask a plain question such as "What is the full form of NASA?". You should see a short spoken answer of up to three sentences, not a list.

## 5. Continue an existing chat

Do:
1. In Terminal, in any folder, run `claude`. Type: `The codeword is PEAR17. Reply with only OK.` Wait for the reply, then type `/exit`.
2. In Cueline, Settings, Ask, set Assistant to Claude Code. Open the Chat pop-up (it reads your recent chats when Settings opens, so reopen Settings if the chat is missing). Pick that chat. It is listed by its first message, with the date.
3. Press Ask, say "What is the codeword?", and press Ask again.

You should see: an answer that says PEAR17. The answer comes from the recent conversation of that chat, given to a new chat as text. Your original chat in Claude Code is unchanged: in Terminal, `cd` to the same folder you used in step 1 (`claude --resume` lists only the current folder's chats), run `claude --resume`, pick it, and its last message is still your own "Reply with only OK."

Then the same with "The chat itself":
4. In Settings, with "Save calls as chats" off, set Continue in to "The chat itself" (it is enabled only while a chat is picked). Press Ask, say "What is the codeword?", and press Ask again.
5. In Terminal, in the same folder, run `claude --resume <id of that chat>`. For Codex, first make a Codex chat (run `codex`, say one line, quit), reopen Settings, pick it, and use `codex resume <id>` instead.
6. Compare the open-later id in Settings (the "This call is saved." command) with the picked chat's id. They must be the same. If Claude shows a different id, note it: the Asks went to a new chat, not the original.

You should see: an answer that says PEAR17, and at the end of your original chat the Ask's question and its answer. The chat was not copied. Settings shows "This call is saved." with the same chat's id in the open-later command, even with "Save calls as chats" off. Set Continue in back to "A copy of the chat" afterwards.

Set the pop-up back to "New chat each call" afterwards.

## 6. Save a call, then open it later

Do:
1. In Settings, Ask, with Assistant set to Claude Code, tick "Save calls as chats".
2. Press Ask, say "Remember the codeword MANGO22", and press Ask again. Then Ask a second time: "What was the codeword?"
3. In Settings, a line says "This call is saved." with a command under it. Press Copy.
4. Open Terminal and paste. The command looks like `cd '<folder>' && claude --resume <id>`.

You should see: the second answer says MANGO22. In Terminal, Claude Code opens the chat named "Cueline call, 12 Dec 14:05" (your date and time) with both Asks in it.

Then untick "Save calls as chats". Loading another script, or changing the assistant, the chat or this switch, starts a new call, and the saved line goes away.

## 7. The same with Codex and with Antigravity

Codex:
1. Set Assistant to Codex (ChatGPT). Tick "Save calls as chats". Ask twice, as in check 6.
2. Press Copy on the saved line and paste it in Terminal. It looks like `codex resume <id>`.
3. To continue a chat instead, make one first: in Terminal run `codex`, type `The codeword is PLUM9. Reply with only OK.`, then exit. Reopen Settings, pick it in the Chat pop-up, untick Save, and Ask "What is the codeword?".

You should see: both Asks in the resumed Codex chat; PLUM9 in the second case. Codex answers arrive whole rather than word by word, and the first Ask takes a few seconds.

Antigravity:
1. Set Assistant to Antigravity (Gemini). Settings says Antigravity always keeps its chats.
2. Ask twice (the save switch can be on or off). Answers take about 7 to 16 seconds.
3. Press Copy on the saved line. It looks like `agy --conversation <id>`. Paste it in Terminal.

You should see: one conversation with both Asks, whether the switch was on or off. If you pick an existing Antigravity chat, your Asks are added to that chat (there is no copy). Press Check connection once: Settings says it made a short chat in Antigravity. That is expected.

A chat that stops part way or fails is never recorded as the call's chat. That is by design.

## 8. Defaults are unchanged

Do:
1. In Settings, Ask: set Assistant to Claude Code, set Chat to "New chat each call", and untick "Save calls as chats".
2. Quit and reopen Cueline.
3. Ask a question, then a follow-up that needs the first ("and when is that?").

You should see: the answer as before, and the follow-up uses the first exchange. No "This call is saved." line. Nothing new in `claude --resume`. The Keys row in Settings is called "Ask" and still shows Control-Option-A.

## 9. One-tap prompts

Needs a working assistant (check 1 for Claude Code). Use a script with a few lines, so the card has something to sit over.

Do:
1. Press Ask. Say something that has a claim in it, such as "Our kettle costs five dollars a month." Look at the card while it listens: four small chips sit in one row at the bottom, "What should I say?", "Follow-ups", "Fact check" and "Sum up". Do not press Ask again.
2. Click "Fact check".
3. When the answer shows, look at its dim question line, then click "Follow-ups" on the answer card.
4. When that answer shows, click "Sum up". Then click the × in the card's corner.
5. Press Ask, say nothing for a couple of seconds, and click "Sum up" while it is still listening.
6. Close the card. Load another script (open any other file), press Ask, say nothing, and click "What should I say?".
7. Press Ask, say a line, wait for the answer, and drag the strip's left or right edge until the strip is about as narrow as it goes. Look at the chip row.
8. Press Ask and, while it says Thinking, look for chips. Then press Cancel.
9. In Claude Code (with the Cueline plugin, check 2), ask: "Use the cueline show_on_strip tool to show the text: hello". Look at the card on the strip, then close it.

You should see:
- (1) the chips on the listening card, under the head and the note, on one line;
- (2) the card goes straight to Thinking with no second Ask press, then an answer of a sentence or two about whether the price claim is right, with the question line reading "Fact check". Your strip stays paused while the card is up and plays again when you close it, as for any Ask;
- (3) the question line now reads "Follow-ups", and the answer is three short numbered questions. Cueline did not listen again (no purple dot in the menu bar appeared);
- (4) the answer is at most four short lines about the call so far, mentioning the price, and the question line reads "Sum up";
- (5) Sum up still answers, from what the call already holds, and says nothing is new or sums up the earlier Asks;
- (6) the error card "Nothing heard yet. Press Ask and let the caller speak first." (a new script starts a new call, so nothing is remembered). Its × closes it and gives the strip back;
- (7) the chips stay on one line and scroll sideways (a trackpad swipe over the row, or Shift and the wheel) instead of wrapping, and the answer keeps its room: a long answer scrolls and its small down arrow sits just above the chips, never over them;
- (8) no chips while it thinks, none on an error card, and none on the card Claude Code put on the strip in step 9.

Then do 1 to 3 again with Codex and with Antigravity as the Assistant (Settings, Ask). With Claude Code, check that the second Ask in step 3 is quick: it did not wait for you to speak.

Windows: not yet. The Windows page never turns the chips on.

## 10. Modes and history

Needs a working assistant (check 1 for Claude Code). Use a script with a few lines.

Do:
1. Open Settings, Ask. Under Answers find "Mode" (General) and "My instructions" (an empty box with "0 of 1000 characters" under it). Open Keys and find "Show last answer", Control-Option-R.
2. Set Mode to Sales. In My instructions type "Always end with the words: ask me about the free trial." Watch the count change as you type. Close Settings.
3. Press Ask, say or have someone say "What does the kettle cost?", press Ask again. Read the answer.
4. Close the card. Set Mode back to General and empty the box. Ask the same question again.
5. Paste a very long text (more than 1,000 characters) into My instructions.
6. With the strip showing a script, press Control-Option-R before any Ask in this call.
7. Ask three different questions in a row, closing nothing in between: press Ask, speak, press Ask again, and when the answer shows, press Ask again for the next one (or close the card each time). After the third answer look at the top right of the card.
8. With the third answer showing, press Control-Option-Left. Press it again. Press it once more. Then press Control-Option-Right twice.
9. First step a long answer (one that scrolls) with Control-Option-Down to its last part, then page to another long answer with Control-Option-Left. Then click the left arrow of the pager, then the right one. Press the line keys (Control-Option-Down and Up) on an older answer.
10. Close the card with its ×. Press Control-Option-R. Press it again while the card is up. Close the card.
11. With no card up, press Control-Option-Right and Left and look at the pill (it shows the pace).
12. Load another script (open any other file) and press Control-Option-R.

You should see:
- (1) the Mode pop-up lists General, Sales, Demo, Interview and Support; the box and the count are there; "Show last answer" shows Control-Option-R;
- (2) the count goes up as you type;
- (3) a sales-leaning answer that follows your instruction (the exact wording is the assistant's, so judge by the tone and the closing words, not letter for letter);
- (4) an ordinary answer like before the change;
- (5) the box stops at 1,000 characters and the count reads "1000 of 1000 characters";
- (6) nothing happens: no card, and the strip keeps going;
- (7) on the third answer a small "‹ 3/3 ›" beside the × (and none after only one answer);
- (8) the first Left shows the second answer's question and answer with "‹ 2/3 ›", the second shows the first with "1/3" and a dimmed left arrow, the third does nothing (it stops, and the card stays). Right twice brings the third back. The pace shown in the pill does not change. Nothing new was sent: no Thinking, no purple dot, no new chat in your assistant;
- (9) the answer you page to starts at its top with nothing lit, not scrolled to where the last one ended; the arrows do the same as the keys, and the line keys step through the older answer's parts as usual. No chips show on an older answer, and they show again on the newest;
- (10) Control-Option-R with no card opens the newest answer (and the strip stays paused while it is up); with the card up it steps one older. The × closes it and gives the strip back;
- (11) the pace changes as it always did, and it also changes under a card with only one answer;
- (12) nothing happens: a new script starts a new call with no history.

Do 3 again with Codex and with Antigravity as the Assistant (Settings, Ask). With "Save calls as chats" on, paging back through answers does not add anything to the saved chat.

Windows: not yet. The Windows page shows no pager and the pace keys keep changing the pace.

## 11. Type a follow-up

Needs a working assistant (check 1 for Claude Code). The focus checks (steps 9 to 18) can only be done by a person: no check run by an agent can see which window has the keyboard, the caret, or a screen share. Use a script with a few lines.

Do:
1. Open Settings, Keys. Find "Type a follow-up", Control-Option-T. Close Settings.
2. Open TextEdit with a new document and click into it, so it has the keyboard.
3. Press Ask, say or have someone say "What does the kettle cost?", press Ask again. Look at the chip row on the answer card.
4. Click the **Type** chip. Look at the bottom of the card, then type "And is there a student discount?" without clicking anything.
5. Press Return. Wait for the answer. Look at the question line. Then type a few letters.
6. Press Control-Option-T. Type a question of three or four lines' worth (more than 80 characters), and press Return.
7. Press Control-Option-T, type "hello", and press Escape. Then type a few letters.
8. Close the card with its ×. Press Control-Option-T with no card up. Type "What is the warranty?" and press Return.
9. Copy a word in TextEdit (Command-C). Press Control-Option-T, then Command-V in the field, then Command-A, then press Left and Right a few times, then Escape.
10. Press Control-Option-T, then click into TextEdit's window.
11. Press Control-Option-T and do nothing for 30 seconds. Then type a few letters.
12. Press Control-Option-T, then press Control-Option-H (hide the strip). Type a few letters. Press Control-Option-H again.
13. Press Control-Option-T, click inside the field between two words you typed, and drag across a word.
14. Keynote: start a slideshow (full screen). Press Ask on a question, then Control-Option-T, type a question and press Return. When the answer shows, press the Right arrow key (not with Control-Option).
15. Zoom (or Teams): join a test meeting full screen and share your screen. With the shared screen visible on another device (or record it), press Control-Option-T, type a question, press Return. Also try Escape halfway through a word.
16. Blink: start a Keynote slideshow with a dark slide. Press Control-Option-T, then Escape, and watch the strip closely as the field closes. Do it again with Return (type a short question first), and once more with Control-Option-H (hide) while the field is open.
17. Input method: add Japanese (Romaji) in System Settings, Keyboard, Input Sources, and switch to it. Press Control-Option-T, type "nihongo", press Space to see kanji choices, then Return to pick one. Type "kana", then Escape to cancel the conversion. Then press Return. Switch back to your usual input source.
18. Settings left open: open Cueline's Settings, then click into TextEdit (or start a Keynote slideshow) so Settings stays open behind it. Press Control-Option-T, type a few letters, press Escape, then type a few more letters.

You should see:
- (1) "Type a follow-up" shows Control-Option-T;
- (3) a "Type" chip first in the row, before "What should I say?";
- (4) a one-line field in place of the chips, with "Type a follow-up" in grey and a blinking caret; the letters go into the field, not into TextEdit. TextEdit stays the app in the menu bar (its name stays at the top left);
- (5) Thinking, then a new answer with "And is there a student discount?" as its question line; the field is gone, and the letters typed after go into TextEdit again;
- (6) the question line shows the start of your question and ends in "…"; the answer is about the whole question;
- (7) the field closes, the answer stays up, and the letters go into TextEdit;
- (8) a card titled "Ask a question" with an empty field and the strip paused; after Return, Thinking, then the answer with "What is the warranty?" as its question line;
- (9) Command-V pastes the word, Command-A selects the field's text, Left and Right move the caret and never change the lit part of the answer or your script line; after Escape the keyboard is back in TextEdit;
- (10) the field closes at once and TextEdit has the keyboard;
- (11) after 30 seconds the field closes by itself and the letters go into TextEdit;
- (12) hiding the strip closes the field and the letters go into TextEdit; when the strip shows again the field is closed;
- (13) the click puts the caret where you clicked, and the drag selects the word; the strip does not move;
- (14) the slideshow stays full screen the whole time and never switches to the Keynote editor or another Space. While the field is open the arrow keys move the caret; after Return the Right arrow advances the slide again;
- (15) Zoom stays full screen and in front; nobody watching the share sees the strip, the field, the caret or the typed text, before or after Return;
- (16) the strip does not flash or flicker when the field closes by Escape or Return (note it if you see even one frame), and when you hide it with the field open it simply goes, without coming back for a moment first;
- (17) Return that picks a kanji only picks it: nothing is sent and the field stays open. Escape that cancels the conversion only cancels it: the field stays open. The last Return sends the question in Japanese;
- (18) Settings does not come to the front, and after Escape the letters go into TextEdit (or the slideshow), not into Settings. Note it if Settings takes the keys.

If the field shows but takes no keys, or shows no caret, note which step and which app was in front: that is the one thing about this feature that no automated check can confirm.

Windows: not yet. The Windows page never shows the Type chip or the field.

## 12. Recap

Needs a working assistant (check 1 for Claude Code). Use a script with a title (the first heading or the file name) and a call, or a second person, to ask questions.

Do:
1. Click the menu bar icon. Look at "End Call and Write Recap" (under Ask Hears).
2. Open Settings, Ask. Find "Save recaps to": it should say None, with Choose and Clear (Clear is grey). Leave it as it is. Close Settings.
3. Press Ask, have the caller ask something about your script, press Ask again to send. Close the card. Do it once more with another question.
4. Click the menu bar icon and choose **End Call and Write Recap**. Look at the strip while it works, and press Ask (Control-Option-A) once during that time.
5. When the recap shows, read it. Look for the chip row. Then press Control-Option-T.
6. Press Control-Option-Left once, then Control-Option-Right. Close the card.
7. Press Ask, ask one more question, send it. Look at the answer card's pager, and what the answer says about earlier questions.
8. Open Settings, Ask, click Choose next to "Save recaps to", pick a new empty folder (for example `~/Documents/Cueline Recaps`, make it with New Folder), and close Settings. Run a short call again (two Asks) and choose End Call and Write Recap. Then open the folder in Finder and open the file in a text editor. In Terminal run `ls -l` on the folder.
9. Choose End Call and Write Recap again after two more Asks in the same minute with the same script. Look at the folder.
10. In Settings, Ask, click Clear. Run two Asks and End Call. Look at the folder.
11. Press Ask and, while it is listening, choose End Call and Write Recap from the menu. Do the same while the answer is Thinking, and with the Type field open (click Type on an answer card first).
12. Run two Asks with Wi-Fi on. Then turn Wi-Fi off and choose End Call and Write Recap. Turn Wi-Fi on and choose it again.
13. With "Save calls as chats" ticked, run two Asks, choose End Call and Write Recap, then in Terminal run the command Settings showed under "This call is saved." (it stays on screen until the next Ask, which starts a new chat).
14. Pick Sales as the Mode in Settings, Ask, run two Asks, and choose End Call and Write Recap.
15. Start an answer, and while it is still being written look at the menu item. Then load another script with the menu (Open Script) after two Asks, and look at the menu item again. Then quit Cueline in the middle of a recap.

You should see:
- (1) the item greyed out, since no Ask has been answered yet;
- (2) "None", and the note "Recaps are shown on the strip; a file is written only if you pick a folder.", and under it a second grey note that says the file has the script title, the date, the Summary, the Action items and the questions and answers, that a spoken question's line is what the caller said, and that the rest of the words heard are not in it;
- (4) a card that says "Writing recap…" and the strip paused; the Ask key does nothing and the pill says "Writing the recap. Ask is back in a moment."; after a few seconds, up to 2 minutes, the card changes to the recap;
- (5) the question line "Recap", a line "Summary" with up to 5 short lines, a line "Action items" with lines that start with "- " (or "No action items."), and no dashes other than those. No chips. Control-Option-T does nothing;
- (6) the call's two earlier answers, each with its own question line; the pager says 2 of 3 and 3 of 3;
- (7) one answer, no pager, and no mention of the earlier questions: it is a new call;
- (8) a file named `Cueline recap <date> <time> <script title>.md`; it starts with "# Call recap: <title>", then the date and time, "## Summary", "## Action items" and "## Questions and answers" with the questions and answers; each question line is the caller's own last line as heard (that is expected), and no other heard text is in it. `ls -l` shows `-rw-------`;
- (9) a second file with " 2" before ".md"; the first is unchanged;
- (10) no new file, and the recap still shows on the strip;
- (11) the listening or thinking Ask stops, the field closes, and the recap runs from the earlier answered Asks (the item is grey when there is none, so there is nothing to choose);
- (12) with Wi-Fi off: a card "The recap did not work." with the reason and "The call is kept: choose End Call and Write Recap to try again."; with Wi-Fi on, the same menu item works and nothing was lost;
- (13) the chat has the two Asks and then the recap as its last turn;
- (14) a recap that leans on the sales points (value, objections);
- (15) the item is grey while the answer is arriving and on again once it is done; it is grey with no answered Ask in the new call; a quit during a recap writes no recap and no file.

Windows: not yet. The Windows page never shows "Recap" cards; the menu item and the settings row are Mac only for now.

## 13. Ask about my screen

Needs macOS 26, Claude Code or Codex signed in (check 1), and a script. A second display helps for step 6. The screen picture shows other windows and notifications on that screen, so close anything private first. You grant the permission yourself; nothing here can be done without a real screen.

1. Open Settings, Ask. Find "Screen" with "Ask can include my screen" unticked, and read its note. Choose Antigravity as the assistant, then Claude Code again.
2. With the switch off, press Control-Option-S in TextEdit.
3. Tick "Ask can include my screen". macOS asks for Screen Recording. Allow it (System Settings, Privacy & Security, Screen Recording, switch Cueline on), then quit Cueline from the menu and open it again. Every rebuild loses this permission (the build is signed ad hoc, so each one looks like a new app): after `./mac/build.sh`, select the old Cueline row in that list, press the minus button, add the new `mac/build/Cueline.app` with the plus button, switch it on, and open Cueline again.
4. Open a browser page with a big, obvious word on it and put the mouse over it. Press Control-Option-S. Let the caller say (or play) "What is the big word on my screen?" and press Control-Option-S again.
5. Leave Settings open on the same screen and repeat step 4.
6. With two displays, repeat step 4 with the mouse on the second display, then on the first.
7. Press the Ask key (Control-Option-A, not the screen key) and ask something plain.
8. Press Control-Option-S, let the caller say a claim, and tap the Fact check chip on the listening card.
9. On that answer card tap Sum up, then press Control-Option-T and type a follow-up about the screen.
10. Press Control-Option-S, then hold it for about a second. Then press the Ask key and ask something plain.
11. Remove Cueline from Screen Recording (or rebuild so the grant is lost), then press Control-Option-S. Look at Settings, Ask.
12. Tick "Save calls as chats". Ask one plain question, one with Control-Option-S, then one more plain question. Copy the command Settings shows under "This call is saved." and run it in Terminal. With Claude Code, also run `grep -l '"type":"image"' ~/.claude/projects/*/*.jsonl` (add the folder of the call's chat if it is not there).
13. With Codex as the assistant, ask with the screen key. While the answer is arriving run `ls -l ~/Library/Application\ Support/Cueline/ask`, and again when it is done.
14. Press Control-Option-S, then tick the switch off in Settings, then press the Ask key to send.
15. Press Control-Option-S, wait until you see the listening card, then in Settings choose Antigravity as the assistant (that lets go of the screen key). Press the Ask key to send. Choose Claude Code again.
16. After a screen Ask, choose End Call and Write Recap.
17. Developer check, no screen involved: make any picture with the words TEST 42 on it (a generated one, not a screenshot) and run `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --ask-check "What text is in the image?" --image <file>` once with `--assistant codex` and once without. Delete the picture afterwards.
18. Pick a chat in Settings, Ask (one where you told the assistant a codeword, say "saffron"), choose Continue in "A copy of the chat", and tick Save calls as chats. Ask with Control-Option-S "What was the codeword in my chat?". Then repeat with Continue in "The chat itself", once as the call's first Ask and once after a plain Ask.
19. With Save calls as chats ticked and no chat picked, ask one plain question, one with Control-Option-S (about the screen), then tap Sum up and press Control-Option-T to type "What did I just ask about the screen?".

You should see:
- (1) the switch off by default and a note that says one picture of the screen under your mouse is sent, only when you use the screen key, to your own Claude Code, with the words heard and your script lines, that Cueline's own windows are not in it and the picture is never saved, and that with Keep listening running one press takes the picture and sends it at once with the last 90 seconds heard, with no listening card to cancel, and takes no picture if nothing was heard. With Antigravity the switch is greyed out and the note says "Antigravity can't take pictures.". In Settings, Keys the "Ask about my screen" row says "Off: turn on Ask can include my screen" while the switch is off (and "Off: this assistant can't take a picture" with Antigravity);
- (2) nothing from Cueline: the key is not registered while the switch is off;
- (3) the permission prompt. With the switch on and no permission, Settings shows an orange line and an "Open Screen Recording Settings" button;
- (4) the listening card with a small "Screen" tag next to "Listening", then an answer card whose question line starts with "Screen: " and whose answer is about that word;
- (5) the answer never mentions Settings or the strip: Cueline's own windows are not in the picture;
- (6) the answer is about the display the mouse was on each time;
- (7) no "Screen" tag, and an answer that does not talk about a screen;
- (8) the answer card says "Screen: Fact check" and the check can use what is on the screen;
- (9) no picture for the Sum up answer and the typed follow-up (neither says "Screen: " and neither describes the screen);
- (10) the hold cancels and the card closes; the next Ask has no tag;
- (11) the card "Cueline can't see your screen. Allow Screen Recording in System Settings, then try again.", no listening, nothing sent. Settings shows the orange permission line;
- (12) the saved chat holds the two plain questions and not the screen one, and `grep` prints no file for the image;
- (13) one file `screen-<id>.jpg` with `-rw-------` while Codex runs, and none afterwards;
- (14) the Ask goes out as an ordinary one (no picture) and the pill says "No screen picture sent: Ask can include my screen is off.". Control-Option-S now does nothing in Cueline;
- (15) Control-Option-S is let go as soon as Antigravity is chosen, so another app gets it and Cueline never sees a second press; the Ask key's send goes out with no picture and the pill says "No screen picture sent. Antigravity can't take pictures.". (With Antigravity chosen first, Settings greys the switch out and shows "Antigravity can't take pictures.");
- (16) the question appears in the recap as asked, without "Screen: ", and nothing says a picture was sent;
- (17) the answer "TEST 42" for both; with Codex the line "temp files in the ask folder once the run ended: 0".
- (18) every screen answer knows the codeword (an unsaved copy of the chat carries its history); your picked chat has no new turns (for Claude Code `ls -l` its file in `~/.claude/projects` is unchanged, for Codex `codex resume` lists no new chat) and `grep -l '"type":"image"'` on the chat files finds nothing new;
- (19) the Sum up answer and the typed answer can talk about the screen Ask's question and answer, which the saved chat itself never saw: the Ask sent them as text.

Windows: not yet. The Windows page ignores the `screen` flag; the key, the capture and the Settings row are Mac only for now.

## 14. Keep listening

Needs macOS 26, Claude Code (or Codex) signed in, a script loaded, and a way to play a "caller" (a second device on a call with this Mac, or a video playing through the speakers). Keep listening hears the call all the time while it is on, so do this when nothing private is being said nearby. Nothing is recorded: the words stay in memory and are gone at the end.

1. Open Settings, Ask. Under Hears find "Listening" with "Keep listening during a call" unticked, and read its note. Tick it.
2. Look at the strip's hear pill (the phone or mic icon left of Ask) and the menu bar logo.
3. Press Ask (Control-Option-A). Let the caller say "What does the kettle cost?" and press Ask again.
4. Close the card. Look at the hear pill, the menu bar logo and the macOS dots at the top right of the screen. Hover over the hear pill, then over the menu bar logo.
5. Let the caller say "And when does it ship?". Wait 2 seconds and press Ask once.
6. Close the card. Wait 2 minutes with nobody talking, then press Ask once.
7. Let the caller say "Is there a discount for schools?", press Ask once, then tap Fact check on the answer card. Then press Control-Option-T, type "Can we do Friday?" and press Return.
8. Switch the hear pill to the caller icon, say something yourself, and press Ask once. Switch back to the mic icon.
9. Close the lid (or choose Sleep from the Apple menu) for 30 seconds, open it, unlock, wait 5 seconds, let the caller speak and press Ask once. Then lock the screen (Control-Command-Q) for 30 seconds, unlock, and do the same.
10. Plug in (or connect) a headset, then unplug it, three times in a row. Let the caller speak and press Ask once.
11. Turn Wi-Fi off, let the caller speak and press Ask once. Turn Wi-Fi on and press Ask once more.
12. Choose End Call and Write Recap in the menu bar menu.
13. Press Ask once (a new call: it listens as a first Ask), ask something, then load another script.
14. Press Ask and ask something, then untick "Keep listening during a call" in Settings. Press Ask.
15. Tick it again, press Ask and ask something, then quit Cueline from the menu.
16. Untick it. Press Ask twice as in the old two-press flow.
17. Start a screen share of the whole screen (Zoom, Teams or QuickTime screen recording) with keep listening on, and look at what is shared.
18. **10-minute soak.** Tick the switch, press Ask, ask one question, close the card and leave it for 10 minutes: 5 with the caller talking, 5 in silence. Meanwhile run `top -l 0 -s 10 -stats pid,command,cpu,mem | grep -E "CuelinePresent|localspeech|coreaudiod"` in Terminal, and open Activity Monitor's Energy tab. Then press Ask once.
19. Developer check of the CPU in silence, no strip: quit Cueline, run `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --live-soak 120` in one Terminal window and `top -l 13 -s 10 -stats pid,command,cpu,mem | grep -E "CuelinePresent|localspeech|coreaudiod"` in another. It prints counts only (never words) and keeps no audio.
20. Open Cueline with the switch ticked and press Ask once (the listening card shows). While the card is up, untick "Keep listening during a call" in Settings. Let the caller speak and wait 60 seconds.
21. Tick it again and press Ask twice as a first Ask. Lock the screen for 10 seconds and unlock it; right away, while the dots are still hollow, untick the switch in Settings.
22. Screen key while it runs (needs section 13's switch on and Screen Recording allowed; close anything private on that screen first). Tick Keep listening, press Ask twice as a first Ask and close the card. Let the caller say "What does this chart show?", wait 2 seconds and press Control-Option-S once. Close the card, wait 2 minutes with nobody talking, then press Control-Option-S once more.
23. With the mic icon, press Ask twice as a first Ask, close the card, and say something yourself ("my private aside"). Untick Keep listening in Settings, then switch the hear pill to the caller icon. Choose End Call and Write Recap.

You should see:
- (1) the switch off by default, and a note that says the call audio and your microphone are heard the whole call from your first Ask, the words are turned into text on this Mac and kept only in memory until the call ends, they leave the Mac only when you Ask, use a prompt or End Call (one press sends the last 90 seconds, and the screen key sends them at once with one picture), that a chat your assistant keeps (Save calls as chats, The chat itself, or Antigravity) keeps what is sent, the recap's call text included, and the macOS purple and orange indicators stay on;
- (2) no dot anywhere: turning it on starts nothing by itself;
- (3) the usual listening card, then the answer;
- (4) a small still dot at the corner of the hear pill and on the menu bar logo; the purple dot (and the orange dot with the mic icon) stay on after the card closed. The pill's tip starts "Keep listening is on. Cueline is listening to the call."; the logo's tip is "Cueline is listening to the call";
- (5) no listening card: the card goes straight to thinking and the answer is about shipping. The question line is "And when does it ship?". The kettle question is not sent again (it is in the call's memory);
- (6) the pill says "Nothing heard in the last 90 s" and nothing is sent;
- (7) the Fact check answer is about the discount without a new listen, and the typed answer knows about the discount talk;
- (8) the answer has no words of yours, and its question line is what the caller just said (not "Can we do Friday?" from step 7: a press with a typed or chip answer up is a plain Ask); the mic dot (orange) goes off with the caller icon and comes back with the mic icon. The recap in step 12 then has only the caller's side of the call text (your words already sent with an Ask stay in its question list);
- (9) while asleep or locked the macOS dots are off and the strip's and logo's dots are hollow, with the tips "Keep listening is on, but not hearing the call right now"; a few seconds after waking or unlocking the macOS dots come back, the dots are solid again, and the press answers from what the caller said after;
- (10) it keeps listening (a short gap at each change is fine), no crash, and the press answers. If it cannot get the audio back the pill says "Keep listening stopped. Your next Ask starts it again." and the dots go off;
- (11) an error card for the press while offline, and listening goes on: the next press answers, and its answer is about what the caller said before the offline press too (a failed Ask does not move the window on);
- (12) the recap covers the call from your first Ask on (also what was said between Asks), the strip's and the logo's dots and the macOS dots go off, and a recap file (if a folder is set) has no call transcript in it;
- (13) the dots go off when the script loads, and the next Ask listens as a first Ask;
- (14) unticking stops listening at once (all dots off) and the next press listens as before, with two presses; End Call is still on and its recap still has what was heard;
- (15) all dots go off at quit;
- (16) the old flow exactly as before: no dot, listening card, second press sends, dots off after;
- (17) the strip (with its dot) is not in the share; the menu bar logo's dot and the macOS dots are, as for any app that records;
- (18) write down the CPU of CuelinePresenter, localspeechrecognition and coreaudiod, talking and in silence, and the Energy Impact. The press after 10 minutes answers within the usual time and the strip never stalls. Memory of CuelinePresenter does not keep growing in silence;
- (19) "keep listening started: yes", a line every 10 s, and the CPU numbers to compare with the report's;
- (20) after 60 seconds the listen ends and its Ask is answered as ever, but listening does not go on: no dot on the hear pill or the logo, and the macOS dots go off;
- (21) after unlocking the dots turn solid again within a few seconds; unticking while they are hollow turns everything off (no strip or logo dot, and the macOS purple and orange dots go off within a few seconds and stay off);
- (22) the first press shows no listening card: the card goes straight to thinking, its question line starts "Screen: ", and the answer is about the chart; the second press takes no picture, sends nothing, and the pill says "Nothing heard in the last 90 s";
- (23) the recap's text (and the recap prompt, if you look in the assistant's chat) has none of your own words.

## Things worth telling the next agent

- If check 5 or 6 fails for Claude, say what the card showed. The folder a Claude chat runs in when Asks go to the chat itself has not yet been seen with a real login. A Claude copy is a new chat given the picked chat's recent conversation (about the last 12,000 characters) as text; its tool lists and tool steps are left out. If an answer ever shows tool-call text, Ask should stop and say it tried to use a tool: note what the card showed.
- If an assistant says "is not installed" though it works in Terminal, say which one.
