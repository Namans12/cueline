using Cueline.Core;
using Cueline.Windows;

namespace Cueline;

static class Program
{
    /// <summary>
    /// Cueline.exe                       the app (a second launch exits quietly)
    /// Cueline.exe --self-check [file]   checks the strip window and its page, prints the result, exits 0 when all is right
    /// Cueline.exe --settings-snapshot f  draws the Settings window (never shown) into a PNG and exits
    /// Cueline.exe --speech-check [file] what Follow my voice would use (model, libvosk, microphone), exits 0 when ready
    /// Cueline.exe --ask-check "question" [file] [--model sonnet]  asks your Claude Code one question, as Ask would
    /// Cueline.exe --hear-check [file] [--mic] [--plain]  plays two spoken clips and prints what Ask hears of them
    /// Cueline.exe --windows-check [file] [--no-focus]  verification by hand (README): exits 0 when all is right
    /// Cueline.exe --show-in-capture     verification only: the strip shows in screenshots (the self-check fails with it)
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        CaptureGuard.ShowInCapture = args.Contains("--show-in-capture");
        ErrorReporting.OptOut();   // first: every mode loads the settings, which hold the script

        var with = Array.IndexOf(args, "--with");   // the checks only: a stand-in for the assistant
        if (with >= 0 && with + 1 < args.Length && args.Any(a => a is "--ask-check" or "--windows-check")) Ask.AssistantCli.Instead = args[with + 1];

        var snap = Array.IndexOf(args, "--settings-snapshot");
        if (snap >= 0 && snap + 1 < args.Length) return RunLoop(() => Task.FromResult(SelfCheck.SettingsSnapshot(args[snap + 1])));

        var check = Array.IndexOf(args, "--self-check");
        if (check >= 0)
        {
            var outFile = check + 1 < args.Length && !args[check + 1].StartsWith("--") ? args[check + 1] : null;
            return RunLoop(() => SelfCheck.RunAsync(outFile));
        }
        var windows = Array.IndexOf(args, "--windows-check");
        if (windows >= 0)
            return RunLoop(() => WindowsCheck.RunAsync(windows + 1 < args.Length && !args[windows + 1].StartsWith("--") ? args[windows + 1] : null, args));
        var ask = Array.IndexOf(args, "--ask-check");
        if (ask >= 0 && ask + 1 < args.Length)
            return Ask.AskCheck.Run(args[ask + 1], args, ask + 2 < args.Length && !args[ask + 2].StartsWith("--") ? args[ask + 2] : null);
        if (args.Contains("--chat-list-check")) return Ask.AskCheck.Chats(args.SkipWhile(a => a != "--chat-list-check").Skip(1).FirstOrDefault(a => !a.StartsWith("--")));
        var hear = Array.IndexOf(args, "--hear-check");
        if (hear >= 0)
            return RunLoop(() => Ask.HearCheck.RunAsync(hear + 1 < args.Length && !args[hear + 1].StartsWith("--") ? args[hear + 1] : null, args));
        var speech = Array.IndexOf(args, "--speech-check");
        if (speech >= 0)
            return Speech.SpeechCheck.Run(speech + 1 < args.Length && !args[speech + 1].StartsWith("--") ? args[speech + 1] : null);

        using var single = new Mutex(true, @"Local\Cueline.Presenter.SingleInstance", out var first);
        if (!first) return 0;
        Log.Start();
        Log.Write("start" + (CaptureGuard.ShowInCapture ? " (--show-in-capture: the strip is NOT hidden from capture)" : ""));
        PresenterApp? app = null;
        Application.ThreadException += (_, e) => Log.Write("error: " + e.Exception);
        return RunLoop(async () =>
        {
            app = new PresenterApp(PresenterParts.Default);
            app.StartPlugin();
            Ask.ScreenFile.Sweep(Ask.AssistantCli.Folder);
            Plugin.PluginHelper.InstallInBackground();
            await app.StartAsync();
            return -1;   // keep running until Quit
        });
    }

    /// <summary>Runs `work` on the UI thread inside the message loop (WebView2 needs one). The loop ends when
    /// `work` returns a code of 0 or more, or when Application.Exit is called.</summary>
    static int RunLoop(Func<Task<int>> work)
    {
        var context = new ApplicationContext();
        var code = 0;
        void Begin(object? s, EventArgs e)
        {
            Application.Idle -= Begin;
            _ = Go();
        }
        async Task Go()
        {
            try
            {
                var c = await work();
                if (c < 0) return;
                code = c;
            }
            catch (Exception e)
            {
                Log.Write("fatal: " + e);
                code = 2;
            }
            context.ExitThread();
        }
        Application.Idle += Begin;
        Application.Run(context);
        return code;
    }
}
