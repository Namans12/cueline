using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Cueline;

/// <summary>
/// Keeps Windows Error Reporting from reporting a Cueline crash to Microsoft. A report can carry a memory dump, and
/// Cueline's memory holds the script and what the microphone heard, which must never leave this PC.
///
/// Chosen: WerAddExcludedApplication with the exe's name for the current user only. It adds the name to
/// HKCU\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications, the list of applications WER does
/// not report at all, and needs no administrator rights. It is called at every start (it costs one registry write),
/// so the portable copy is covered too; the installer also removes the value when Cueline is uninstalled.
///
/// Not chosen, because a report would still be made and, with the usual consent setting, sent without asking:
/// SetErrorMode(SEM_NOGPFAULTERRORBOX) and WER_FAULT_REPORTING_NO_UI only hide the crash dialog; the other
/// WerSetFlags flags change how a dump is taken, not whether; WerRegisterExcludedMemoryBlock leaves out one block,
/// not the managed heap where the text lives. Turning WER off for the whole user (its Disabled value) would also
/// silence every other app.
/// </summary>
static class ErrorReporting
{
    const string ExcludedKey = @"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";

    static string ExeName => Path.GetFileName(Environment.ProcessPath) is { Length: > 0 } n ? n : "Cueline.exe";

    /// <summary>Adds this exe to the current user's WER exclusion list. Never throws; a failure is logged.</summary>
    public static void OptOut()
    {
        try
        {
            var hr = WerAddExcludedApplication(ExeName, false);
            if (hr != 0) Log.Write($"error reporting: could not exclude {ExeName} (0x{hr:X8})");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Write("error reporting: wer.dll is not available: " + e.Message);
        }
    }

    /// <summary>True when the current user's exclusion list has this exe (for the self-check).</summary>
    public static bool Excluded
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ExcludedKey);
            return key?.GetValue(ExeName) is int v && v != 0;
        }
    }

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    static extern int WerAddExcludedApplication(string exeName, bool allUsers);
}
