namespace Cueline.Core;

/// <summary>
/// The "Copy AI Prompt" text: one prompt that works in any chat AI or coding agent and turns whatever script,
/// slides, notes or draft it has into a Cueline presenting script. Word for word ScriptPrompt.swift; Cueline.Checks
/// compares the two at every build. Built from lines joined with a newline rather than multi-line literals, because
/// a checkout with Windows line endings would put carriage returns into those.
/// </summary>
public static class ScriptPrompt
{
    static readonly string[] Example =
    [
        "---",
        "title: <short title>",
        "wpm: 140",
        "---",
        "",
        "# <Slide or section name>",
        "> <optional note for me: a slide change or an action, never read aloud>",
        "<first spoken line>",
        "<line with a number, version or acronym> {say: <how to say it>}",
        "<line before a deliberate pause> {pause: 1}",
    ];

    static readonly string[] Rules =
    [
        "Rules:",
        "- Start with front matter giving the title and wpm: 140.",
        "- One \"# Heading\" for each slide or section. Headings are not read aloud.",
        "- One spoken sentence or clause per line, 6 to 16 words. Split long sentences.",
        "- No times. Cueline paces the lines from their word count and follows my voice.",
        "- Use \"> notes\" (lines starting with \">\") for slide changes or actions, such as \"> Next slide\" or \"> Open the demo\". They are never read aloud.",
        "- Add {say: ...} at the end of a line when the spoken words differ from the written ones (numbers, versions, acronyms, symbols).",
        "- Add {pause: 1} at the end of a line where I should stop for a moment, such as after a question or before the key point.",
        "- Plain spoken English: short words, active voice, no filler, no hype, no em dashes, no new claims beyond the material.",
        "- No emoji and no stage directions inside spoken lines.",
    ];

    static readonly string[] WhereToPutIt =
    [
        "## Where to put it",
        "- If you are a coding agent that can write files: save the script as `<talk-name>.cueline.md` in the current folder, with no code fence around it, then reply with its path and list each line you were unsure about (a fact, a name or a pronunciation), one short bullet each. I will drop the file on the Cueline strip.",
        "- If you are a chat AI: reply with the script in one fenced markdown block, then, outside the block, list each line you were unsure about (a fact, a name or a pronunciation), one short bullet each.",
    ];

    public static string Build() => string.Join("\n\n",
        "I will read a talk aloud from Cueline, a teleprompter that sits at the top of my screen while I present and follows along as I speak. Make my talk Cueline-ready: write the words I will say, ready to read, not slide text or an essay.",
        "## Start from what you have\nUse the script, slides, notes or draft you already have. Read them from the project if you can, or use what I pasted after this prompt.\n- If a script already exists, reshape it without changing its meaning or adding claims, into the format below.\n- If there is no script yet, write one from the material.\n- If a line needs a fact, number or name the material does not give, write a short placeholder such as [number] instead of guessing.",
        "## Cueline format\nThe script looks like this:\n\n```markdown\n" + string.Join("\n", Example) + "\n```\n\n" + string.Join("\n", Rules) + "",
        string.Join("\n", WhereToPutIt));
}
