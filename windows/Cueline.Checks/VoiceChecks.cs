using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The voice mode's pure parts: status messages, the speech language, the transcript and the throttle.</summary>
static class VoiceChecks
{
    static RunningTranscript.Piece P(string text, double? start) => new(text, start);

    public static void Run()
    {
        Check("every voice status has a plain message", () =>
        {
            foreach (var s in VoiceStatus.All("English (United States)"))
            {
                Expect(s.Message.Trim().Length > 0, $"{s} has no message");
                NoDashes(s.Message);
            }
            Equal("Listening", VoiceStatus.Listening.Message);
            Equal("Getting speech ready\u2026", VoiceStatus.GettingReady.Message);
            Equal("Microphone access is off. Turn it on in Windows Settings, Privacy & security, Microphone.", VoiceStatus.NeedsMicrophone.Message);
            Equal("No offline speech for French (France) on this PC.", VoiceStatus.NoOfflineSpeech("French (France)").Message);
            Equal("Could not start the microphone. Check Sound in Windows Settings.", VoiceStatus.CannotListen.Message);
            Equal("Listening stopped. Choose Follow my voice to start again.", VoiceStatus.Interrupted.Message);
        });

        Check("only listening and getting ready keep the voice mode on", () =>
        {
            Expect(!VoiceStatus.Listening.IsFailure && !VoiceStatus.GettingReady.IsFailure);
            foreach (var s in VoiceStatus.All("x").Where(s => s != VoiceStatus.Listening && s != VoiceStatus.GettingReady))
                Expect(s.IsFailure, $"{s} should switch back to steady");
        });

        Check("speech language: the system language when supported", () =>
        {
            string[] supported = ["en-US", "en-GB", "en-IN", "fr-FR", "de-DE"];
            Equal("en-GB", SpeechLanguage.Choose("en-GB", supported));
            Equal("en-IN", SpeechLanguage.Choose("en_IN", supported), "dash and underscore forms match");
            Equal("fr-FR", SpeechLanguage.Choose("FR-fr", supported), "case does not matter");
        });

        Check("speech language: the same language in another region before English", () =>
        {
            string[] supported = ["en-US", "fr-CA", "fr-FR", "de-DE"];
            Equal("fr-FR", SpeechLanguage.Choose("fr-BE", supported), "the language's main region first");
            Equal("de-DE", SpeechLanguage.Choose("de", supported));
            Equal("fr-CA", SpeechLanguage.Choose("fr-BE", ["en-US", "fr-CA"]));
        });

        Check("speech language: English (US) otherwise", () =>
        {
            Equal("en-US", SpeechLanguage.Choose("ja-JP", ["en-GB", "en-US", "fr-FR"]));
            Equal("en-US", SpeechLanguage.Choose("ja-JP", []));
        });

        Check("speech language: a stored choice wins only while it is supported", () =>
        {
            string[] supported = ["en-US", "en-GB", "fr-FR"];
            Equal("fr-FR", SpeechLanguage.Resolve("fr-FR", "en-GB", supported));
            Equal("fr-FR", SpeechLanguage.Resolve("fr_FR", "en-GB", supported));
            Equal("en-GB", SpeechLanguage.Resolve("pt-BR", "en-GB", supported));
            Equal("en-GB", SpeechLanguage.Resolve(null, "en-GB", supported));
            Equal("en-GB", SpeechLanguage.Resolve("", "en-GB", supported));
        });

        Check("running transcript is final plus partial text", () =>
        {
            Equal("", Transcript.Running("", ""));
            Equal("your script floats here", Transcript.Running("your script", "floats here"));
            Equal("your script floats", Transcript.Running("your script ", " floats"));
            Equal("your script", Transcript.Running("your script", ""));
            Equal("floats", Transcript.Running("", "floats"));
        });

        Check("running transcript keeps its last 200 characters, from a whole word", () =>
        {
            var all = Enumerable.Range(1, 80).Select(i => $"word{i}").ToArray();
            var words = string.Join(" ", all);
            var t = Transcript.Running(words, "the end");
            Expect(t.Length <= 200, $"too long: {t.Length}");
            Expect(t.EndsWith("word80 the end") && !t.StartsWith(' '));
            Expect(all.Contains(t.Split(' ')[0]), "cut inside a word: " + t.Split(' ')[0]);
            Expect(t.Length > 180, $"kept too little: {t.Length}");
            Equal(200, Transcript.Tail(new string('a', 300), 200).Length, "one long word is cut, not dropped");
            Equal("short text", Transcript.Tail("short text", 200));
        });

        Check("the transcript is cut by characters as the reader sees them", () =>
        {
            var t = Transcript.Tail(string.Concat(Enumerable.Repeat("\U0001F600", 5)), 3);
            Equal(string.Concat(Enumerable.Repeat("\U0001F600", 3)), t, "an emoji is one character, never split");
        });

        Check("speech reaches the strip at most 10 times a second", () =>
        {
            Equal(0.0, Throttle.Delay(5, null), "the first one goes at once");
            Equal(0.0, Throttle.Delay(5.2, 5));
            Equal(0.0, Throttle.Delay(5.1, 5));
            Expect(Math.Abs(Throttle.Delay(5.04, 5) - 0.06) < 1e-9, "waits the rest of the tenth");
        });

        Check("the speech sender sends at most once a tenth, the newest text, never the same twice", () =>
        {
            double now = 0;
            var timers = new List<(double At, Action Run)>();
            var sent = new List<string>();
            var resets = 0;
            var s = new SpeechSender(() => now, (delay, run) => timers.Add((now + delay, run)), sent.Add, () => resets++) { Running = true };
            s.Queue("a");
            Equal(new[] { "a" }, sent.ToArray(), "the first goes at once");
            now = 0.03; s.Queue("a b");
            now = 0.05; s.Queue("a b c");
            Equal(1, timers.Count, "one timer for the rest of the tenth");
            Expect(Math.Abs(timers[0].At - 0.1) < 1e-9);
            now = 0.1; timers[0].Run(); timers.Clear();
            Equal(new[] { "a", "a b c" }, sent.ToArray(), "the newest text, the middle one skipped");
            now = 0.3; s.Queue("a b c");
            Equal(2, sent.Count, "the same text is not sent again");
            s.NewTranscript();
            Equal(1, resets);
            now = 0.31; s.Queue("a b c");
            Equal(3, sent.Count, "after a reset the same words count again");
            s.Running = false;
            now = 1; s.Queue("late");
            Equal(3, sent.Count, "nothing goes once speech has stopped");
        });

        Check("a final that covers only the front keeps the later partial words", () =>
        {
            var t = new RunningTranscript();
            t.Partial([P("your", 0.0), P(" script", 0.3), P(" floats", 0.6), P(" here", 0.9)], end: 1.2);
            Equal("your script floats here", t.Text);
            t.Final("Your script", end: 0.6);
            Equal("Your script floats here", t.Text, "trailing words must not vanish");
            t.Partial([P("floats", 0.6), P(" here", 0.9), P(" while", 1.2)], end: 1.5);
            Equal("Your script floats here while", t.Text);
        });

        Check("a final that covers the whole partial result replaces it", () =>
        {
            var t = new RunningTranscript();
            t.Partial([P("so you never", 2.0)], end: 3.0);
            t.Final("So you never.", end: 3.0);
            Equal("So you never.", t.Text);
            t.Partial([P("lose", 3.1)], end: 3.4);
            Equal("So you never. lose", t.Text);
        });

        Check("without word times a longer partial result is kept whole", () =>
        {
            var t = new RunningTranscript();
            t.Partial([P("a b c d", null)], end: 4);
            t.Final("a b", end: 2);
            Expect(t.Text.EndsWith("a b c d"), "kept until the next partial result: " + t.Text);
        });

        Check("the running transcript never loses its last words over a straight read", () =>
        {
            var t = new RunningTranscript();
            var words = "your script floats here while you talk so you never lose your place".Split(' ');
            int last = 0, settled = 0;   // word i is heard from second i; the partial range starts where finals end
            for (var i = 0; i < words.Length; i++)
            {
                t.Partial(Enumerable.Range(settled, i - settled + 1).Select(j => P((j == settled ? "" : " ") + words[j], j)).ToList(), end: i + 1);
                if (i % 4 == 3)
                {   // a final arrives covering all but the newest word
                    t.Final(string.Join(" ", words[settled..i]), end: i);
                    settled = i;
                }
                var n = t.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                Expect(n >= last, $"the transcript shrank at word {i}: {t.Text}");
                Expect(t.Text.EndsWith(words[i]), $"lost the last word at {i}: {t.Text}");
                last = n;
            }
        });

        Check("clearing the running transcript starts it empty", () =>
        {
            var t = new RunningTranscript();
            t.Final("old words", end: 1);
            t.Partial([P("more", 1)], end: 2);
            t.Clear();
            Equal("", t.Text);
            t.Final(string.Concat(Enumerable.Repeat("word ", 80)), end: 5);
            Expect(t.Text.Length <= Transcript.Limit);
        });
    }
}
