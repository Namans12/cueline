// The "Write a script with an agent" prompts. Both make an AI write a Cueline script:
// buildAgentPrompt is for a coding agent working inside the project (it reads the repo,
// finds the video's timeline and saves a file); buildPrompt is for a chat AI that only
// knows what is pasted into it. Keep the format and rules in step with FORMAT.md.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const fmt = s => `${Math.floor(s / 60)}:${String(Math.round(s % 60)).padStart(2, '0')}`;

  const EXAMPLE = `---
title: <short title>
wpm: 150
---

# <Section name>
> <optional stage note for me, never read aloud>
[0:00.8 - 0:03.4] <first line>
[0:03.6] <line with only a start time>
<untimed line>
<line containing a number or acronym> {say: <how to pronounce it>}`;

  const RULES = `Rules:
- One spoken sentence or clause per line, usually 6 to 16 words. Split long sentences.
- Times are m:ss or m:ss.s from the start of the video, written [start - end] or [start].
- "# Section" headings group lines; they are not read aloud.
- Lines starting with ">" are notes to me; they are not read aloud.
- Add {say: ...} at the end of a line when the spoken words differ from the written ones (numbers, versions, file names, acronyms).
- Add {pause: 1.5} at the end of a line to leave that many seconds of silence after it (untimed lines only need this; timed lines already set their gaps).
- A heading can set its own speaking rate for untimed lines: "# Results {wpm: 140}".
- Plain spoken English: short words, active voice, no filler, no hype, no claims beyond the material.
- No emoji, no stage directions inside spoken lines, no em dashes.
- End on one clear line the viewer should remember.`;

  const extras = ({ audience = '', tone = '', notes = '' }) =>
    [audience.trim() && `Audience: ${audience.trim()}`, tone.trim() && `Tone: ${tone.trim()}`, notes.trim() && `Also: ${notes.trim()}`]
      .filter(Boolean).join('\n');

  /** For Claude Code, Codex or any agent that can read the project and run commands. */
  function buildAgentPrompt({ video = '', loadedName = '', loadedLength = 0, length = 0, audience = '', tone = '', notes = '', file = '' } = {}) {
    const out = (file || '').trim() || 'voiceover.cueline.md';
    const where = video.trim()
      ? `The video is \`${video.trim()}\`.`
      : loadedName
        ? `The video is probably \`${loadedName}\`${loadedLength ? ` (${fmt(loadedLength)} long)` : ''}. Find it in this repository or its output folders.`
        : 'Look for the demo video in this repository (an mp4, webm or mov, often in out/, dist/, media/ or assets/) and for the code or plan that produced it. If you find neither, ask me for its path; if I say there is no video yet, write untimed lines.';
    const target = length
      ? `Target length: ${length} seconds, so about ${Math.round(length * 2.4)} spoken words in total.`
      : loadedLength
        ? `Fit the video (${fmt(loadedLength)}). Talk over its key moments rather than every second.`
        : 'Fit the video. Talk over its key moments rather than every second. With no video, aim for 120 seconds.';
    const more = extras({ audience, tone, notes });

    return `You are writing the voice-over script for this project's demo video. I will read it aloud in Cueline, a teleprompter that highlights each line at the moment I should say it while the video plays silently, so every line has to land on what is on screen.

Work through these four steps, then save the script as a file.

## 1. Learn the project
Read the README, the docs and any pitch, submission or design notes in this repository. Take every claim, number and name from them. If something you would want to say is not backed by the repository, leave it out and tell me at the end.

## 2. Find the video and its timeline
${where}

Build a list of what is on screen and when ("0:00 title card", "0:08 graph appears"). Use the most precise source you can find:
1. If the video was made from code or a written plan (a Remotion or Motion Canvas project, an ffmpeg script, a scene list, a storyboard, captions), read the times from there.
2. Otherwise, if ffmpeg is installed, inspect the video itself (VIDEO is its path):
   - Length: \`ffprobe -v error -show_entries format=duration -of csv=p=0 VIDEO\`
   - Frames, one every 2 seconds, outside the repository: \`mkdir -p /tmp/cueline-frames && ffmpeg -hide_banner -i VIDEO -vf fps=1/2 -q:v 5 /tmp/cueline-frames/f-%03d.jpg\` (frame N is at (N - 1) x 2 seconds). Look at them in order and note where the picture changes.
   - Exact time of a change: \`ffmpeg -hide_banner -ss START -t 3 -i VIDEO -vf fps=4 -q:v 5 /tmp/cueline-frames/z-%02d.jpg\` (frame N is at START + (N - 1) x 0.25 seconds).
   - Hard cuts, as a quick extra (soft transitions and animation will not show up): \`ffmpeg -hide_banner -i VIDEO -vf "select='gt(scene,0.3)',showinfo" -an -f null - 2>&1 | grep -o 'pts_time:[0-9.]*'\`
3. If there is no video yet, skip the timeline.

## 3. Write the script
${target}
- About 2.4 spoken words per second (2.2 to 2.7). No line may need more than 3 words per second; if a moment is too short for what it needs, say less.
- With a video: give every line a start time, and an end time when the next moment is close, so each sentence lands on what it describes. Start a line about half a second after its moment appears and leave short breaths between lines.
- Without a video: leave lines untimed. Cueline times them from the word count.${more ? `\n\n${more}` : ''}

## 4. Save it
Save the script as \`${out}\` in the root of this repository. Do not commit it unless I ask. The file contains only the script, in the format below, with no code fence around it.

Then reply with the file's path, the list of on-screen moments you used, and one short bullet for each line you were unsure about (a fact, a pronunciation or a time).

## Cueline format
The file looks like this:

\`\`\`markdown
${EXAMPLE}
\`\`\`

${RULES}`;
  }

  /** For a chat AI that cannot see the project: everything it knows comes from the form. */
  function buildPrompt({ about = '', length = 120, audience = '', tone = '', haveVideo = false, videoNotes = '', sources = '' } = {}) {
    const words = Math.round(length * 2.4);
    return `You are writing a voice-over script for a short video. I will read it aloud in a teleprompter app called Cueline, which highlights each line at the moment I should say it.

## The video
${about.trim() || '(Describe the video: what it shows, what it is for, and the one thing a viewer should remember.)'}
${audience.trim() ? `\nAudience: ${audience.trim()}` : ''}${tone.trim() ? `\nTone: ${tone.trim()}` : ''}
Target length: ${length} seconds, so about ${words} spoken words in total (2.2 to 2.7 words per second).
${sources.trim() ? `\nFacts and material to draw on (use only these for any claim, number or name):\n${sources.trim()}\n` : ''}
## Timing
${haveVideo
    ? `The video already exists. Here is what happens on screen and when:\n${videoNotes.trim() || '(List the moments: "0:00 title card", "0:08 graph appears", ...)'}\n\nGive every line a start time, and an end time where the next moment is close, so each sentence lands on what it describes. Leave short breaths between lines. A line must never need more than 3 words per second.`
    : `There is no video yet. Leave lines untimed; Cueline times them from the word count. Only add a start time where a line must land on a known moment.`}

## Output format (Cueline Markdown)
Return ONLY the script, in one fenced \`\`\`markdown block, in exactly this format:

\`\`\`markdown
${EXAMPLE}
\`\`\`

${RULES}

After the block, list any line you were unsure about (facts, pronunciation or timing) in one short bullet each.`;
  }

  C.buildPrompt = buildPrompt;
  C.buildAgentPrompt = buildAgentPrompt;
})();
