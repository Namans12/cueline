// The "Write a script with an agent" prompt. Paste it into any AI chat or coding agent;
// it returns a Cueline script you can load straight back into the teleprompter.
(function () {
  const C = (window.Cueline = window.Cueline || {});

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
---
title: <short title>
wpm: 150
---

# <Section name>
> <optional stage note for me, never read aloud>
[0:00.8 - 0:03.4] <first line>
[0:03.6] <line with only a start time>
<untimed line>
<line containing a number or acronym> {say: <how to pronounce it>}
\`\`\`

Rules:
- One spoken sentence or clause per line, usually 6 to 16 words. Split long sentences.
- Times are m:ss or m:ss.s from the start of the video, written [start - end] or [start].
- "# Section" headings group lines; they are not read aloud.
- Lines starting with ">" are notes to me; they are not read aloud.
- Add {say: ...} at the end of a line when the spoken words differ from the written ones (numbers, versions, file names, acronyms).
- Plain spoken English: short words, active voice, no filler, no hype, no claims beyond the material above.
- No emoji, no stage directions inside spoken lines, no em dashes.
- End on one clear line the viewer should remember.

After the block, list any line you were unsure about (facts, pronunciation or timing) in one short bullet each.`;
  }

  C.buildPrompt = buildPrompt;
})();
