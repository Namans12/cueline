using System.Diagnostics;

namespace SpeechHarness;

/// Rough cost of recognising: this process's CPU time and memory from construction to Report. Both engines run in
/// this process (SAPI's SpeechRecognitionEngine is in-process; Vosk is a native DLL), so this is the recogniser's
/// cost plus the harness's small share (pacing and JSON parsing).
public sealed class CpuMeter
{
    readonly Stopwatch wall = Stopwatch.StartNew();
    readonly TimeSpan cpu0 = Process.GetCurrentProcess().TotalProcessorTime;

    public void Report(Dictionary<string, object> info)
    {
        var p = Process.GetCurrentProcess();
        p.Refresh();
        double cpu = (p.TotalProcessorTime - cpu0).TotalSeconds, secs = wall.Elapsed.TotalSeconds;
        info["cpuSeconds"] = Math.Round(cpu, 2);
        info["cpuPercentOfOneCore"] = Math.Round(100 * cpu / Math.Max(secs, 1e-3), 1);
        info["peakWorkingSetMB"] = Math.Round(p.PeakWorkingSet64 / 1048576.0);
        info["privateMB"] = Math.Round(p.PrivateMemorySize64 / 1048576.0);
    }
}
