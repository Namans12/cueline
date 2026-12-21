using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Follow my voice on Windows: Vosk's results, the model files, the microphone's problems.</summary>
static class SpeechChecks
{
    public static void Run()
    {
        Check("the Windows-only voice statuses say plainly what to do", () =>
        {
            Equal("No microphone found. Plug one in, then choose Follow my voice again.", VoiceStatus.NoMicrophone.Message);
            Equal("Speech files are missing from the Cueline folder. Download Cueline again.", VoiceStatus.SpeechMissing.Message);
            Expect(VoiceStatus.NoMicrophone.IsFailure && VoiceStatus.SpeechMissing.IsFailure);
            Expect(VoiceStatus.All("x").Contains(VoiceStatus.NoMicrophone) && VoiceStatus.All("x").Contains(VoiceStatus.SpeechMissing));
        });

        Check("a Vosk partial counts only when its text changes and is not empty", () =>
        {
            var r = new VoskResults();
            Equal(new Heard(false, "your script", 0.5), r.Partial("{\n  \"partial\" : \"your script\"\n}", 0.5));
            Equal(null, r.Partial("{\"partial\" : \"your script\"}", 0.6), "unchanged");
            Equal(new Heard(false, "your script floats", 0.7), r.Partial("{\"partial\" : \"your script floats\"}", 0.7));
            Equal(null, r.Partial("{\"partial\" : \"\"}", 0.8), "cleared");
            Equal(new Heard(false, "your script floats", 0.9), r.Partial("{\"partial\" : \"your script floats\"}", 0.9), "after a clear the same words count again");
        });

        Check("a Vosk final is used unless it is empty, and starts the partials afresh", () =>
        {
            var r = new VoskResults();
            r.Partial("{\"partial\" : \"here\"}", 1.0);
            Equal(new Heard(true, "your script floats here", 1.2), r.Endpoint("{\"text\" : \"your script floats here\"}", 1.2));
            Equal(null, r.Endpoint("{\"text\" : \"\"}", 2.0), "silence only");
            Equal(new Heard(false, "here", 2.1), r.Partial("{\"partial\" : \"here\"}", 2.1), "a final resets the last partial");
            r.Partial("{\"partial\" : \"while\"}", 2.2);
            r.Reset();
            Equal(new Heard(false, "while", 2.3), r.Partial("{\"partial\" : \"while\"}", 2.3), "a reset recogniser repeats count");
        });

        Check("unreadable Vosk JSON is no text", () =>
        {
            Equal("", VoskResults.Text(null, "text"));
            Equal("", VoskResults.Text("", "text"));
            Equal("", VoskResults.Text("not json", "text"));
            Equal("", VoskResults.Text("[1]", "text"));
            Equal("", VoskResults.Text("{\"text\": 3}", "text"));
            Equal("a b", VoskResults.Text("{\"text\": \" a b \"}", "text"));
        });

        Check("a Vosk final replaces the whole partial in the running transcript", () =>
        {
            var t = new RunningTranscript();
            var r = new VoskResults();
            void Take(Heard? h) { if (h is { } x) VoskResults.Apply(x, t); }
            Take(r.Partial("{\"partial\" : \"we shipped it\"}", 1.0));
            Equal("we shipped it", t.Text);
            Take(r.Partial("{\"partial\" : \"we shipped it as\"}", 1.3));
            Equal("we shipped it as", t.Text);
            Take(r.Endpoint("{\"text\" : \"we shipped it as version two\"}", 2.4));
            Equal("we shipped it as version two", t.Text, "never the line twice");
            Take(r.Partial("{\"partial\" : \"our users\"}", 3.0));
            Equal("we shipped it as version two our users", t.Text);
        });

        Check("the speech model is looked for next to the exe, and every file must be there", () =>
        {
            Equal(Path.Combine(@"C:\Apps\Cueline", "models", "vosk-model-small-en-us-0.15"), SpeechModel.PathIn(@"C:\Apps\Cueline"));
            Equal(new[] { "en-US" }, SpeechModel.Languages.ToArray(), "offline languages: the bundled model's");
            var dir = Path.GetDirectoryName(TempFile("README", [1]))!;
            Equal(SpeechModel.Files.Count, SpeechModel.Missing(dir).Count);
            foreach (var f in SpeechModel.Files)
            {
                var p = Path.Combine(dir, f);
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllBytes(p, [1]);
            }
            Equal(0, SpeechModel.Missing(dir).Count);
            File.WriteAllBytes(Path.Combine(dir, SpeechModel.Files[0]), []);
            Equal(new[] { SpeechModel.Files[0] }, SpeechModel.Missing(dir).ToArray(), "an empty file is missing");
        });

        Check("the microphone privacy switches", () =>
        {
            Equal(MicrophoneAccess.Allowed, MicrophoneProblem.Access(null, null, null), "never turned off");
            Equal(MicrophoneAccess.Allowed, MicrophoneProblem.Access("Allow", "Allow", "Allow"));
            Equal(MicrophoneAccess.OffForDevice, MicrophoneProblem.Access("Deny", "Allow", "Allow"));
            Equal(MicrophoneAccess.OffForApps, MicrophoneProblem.Access("Allow", "deny", null));
            Equal(MicrophoneAccess.OffForDesktopApps, MicrophoneProblem.Access(null, "Allow", "Deny"));
        });

        Check("a microphone that will not open gets the plain reason", () =>
        {
            Equal(null, MicrophoneProblem.Status(0, MicrophoneAccess.Allowed, 1));
            Equal(VoiceStatus.NeedsMicrophone, MicrophoneProblem.Status(0, MicrophoneAccess.OffForDesktopApps, 1), "opens but hears silence");
            Equal(VoiceStatus.NeedsMicrophone, MicrophoneProblem.Status(1, MicrophoneAccess.OffForApps, 1));
            Equal(VoiceStatus.NoMicrophone, MicrophoneProblem.Status(2, MicrophoneAccess.Allowed, 0));
            Equal(VoiceStatus.NoMicrophone, MicrophoneProblem.Status(6, MicrophoneAccess.Allowed, 1));
            Equal(VoiceStatus.NoMicrophone, MicrophoneProblem.Status(1, MicrophoneAccess.Allowed, 0));
            Equal(VoiceStatus.CannotListen, MicrophoneProblem.Status(4, MicrophoneAccess.Allowed, 1), "in use in a way we cannot share");
            Equal(VoiceStatus.CannotListen, MicrophoneProblem.Status(32, MicrophoneAccess.Allowed, 1));
        });
    }
}
