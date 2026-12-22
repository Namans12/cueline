using System.Collections;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Cueline.Core;
using Microsoft.Win32.SafeHandles;

namespace Cueline.Ask;

/// <summary>
/// One run of Claude Code (AskChild.swift) in a job of its own, so ending it ends everything it started, and Windows
/// ends it if Cueline goes away for any reason. It is in the job from its first instruction and gets only its three
/// pipes. No window. The input is written, then closed.
/// </summary>
sealed class ChildProcess : IDisposable
{
    readonly object gate = new();
    readonly SafeFileHandle process;
    IntPtr job;
    readonly StringBuilder errors = new();
    readonly Thread errorReader;

    public StreamReader Output { get; }
    public int Id { get; }

    /// <summary>Starts `args[0]` (a full path). Throws Win32Exception when it cannot.</summary>
    public ChildProcess(IReadOnlyList<string> args, IReadOnlyDictionary<string, string> environment, string folder, string input)
    {
        SafeFileHandle? inRead = null, inWrite = null, outRead = null, outWrite = null, errRead = null, errWrite = null;
        var list = IntPtr.Zero;
        var handles = IntPtr.Zero;
        var jobs = IntPtr.Zero;
        var env = IntPtr.Zero;
        try
        {
            job = MakeJob();
            Pipe(out inRead, out inWrite, childReads: true);
            Pipe(out outRead, out outWrite, childReads: false);
            Pipe(out errRead, out errWrite, childReads: false);

            nint size = 0;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
            list = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(list, 2, 0, ref size)) { Marshal.FreeHGlobal(list); list = IntPtr.Zero; throw new Win32Exception(); }
            handles = Marshal.AllocHGlobal(IntPtr.Size * 3);
            Marshal.Copy(new[] { inRead.DangerousGetHandle(), outWrite.DangerousGetHandle(), errWrite.DangerousGetHandle() }, 0, handles, 3);
            jobs = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(jobs, job);
            if (!UpdateProcThreadAttribute(list, 0, HandleList, handles, IntPtr.Size * 3, IntPtr.Zero, IntPtr.Zero) ||
                !UpdateProcThreadAttribute(list, 0, JobList, jobs, IntPtr.Size, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception();

            // Windows wants the names sorted, each "name=value" ending in a zero, and one more zero at the end.
            env = Marshal.StringToHGlobalUni(string.Concat(environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                .Select(e => $"{e.Key}={e.Value}\0")) + "\0");
            var start = new StartupInfoEx
            {
                Size = Marshal.SizeOf<StartupInfoEx>(), Flags = UseStdHandles, Attributes = list,
                Input = inRead.DangerousGetHandle(), Output = outWrite.DangerousGetHandle(), Error = errWrite.DangerousGetHandle(),
            };
            if (!CreateProcessW(args[0], new StringBuilder(CommandLine.Join(args)), IntPtr.Zero, IntPtr.Zero, true,
                    NoWindow | UnicodeEnvironment | ExtendedStartup, env, folder, ref start, out var info)) throw new Win32Exception();
            CloseHandle(info.Thread);
            process = new SafeFileHandle(info.Process, true);
            Id = info.ProcessId;
        }
        catch
        {
            inWrite?.Dispose();
            outRead?.Dispose();
            errRead?.Dispose();
            CloseJob();
            throw;
        }
        finally
        {
            // The child has its own copies: ours must go, or its output would never end.
            inRead?.Dispose();
            outWrite?.Dispose();
            errWrite?.Dispose();
            if (list != IntPtr.Zero) { DeleteProcThreadAttributeList(list); Marshal.FreeHGlobal(list); }
            Marshal.FreeHGlobal(handles);
            Marshal.FreeHGlobal(jobs);
            Marshal.FreeHGlobal(env);
        }
        var utf8 = new UTF8Encoding(false);
        Output = new StreamReader(new FileStream(outRead!, FileAccess.Read, 1), utf8);   // each line as soon as it comes
        errorReader = Background("Cueline ask errors", () =>
        {
            using var r = new StreamReader(new FileStream(errRead!, FileAccess.Read, 1), utf8);
            var part = new char[1024];
            for (int n; (n = r.Read(part, 0, part.Length)) > 0;)
                lock (errors) { errors.Append(part, 0, n); if (errors.Length > 16000) errors.Remove(0, errors.Length - 16000); }
        });
        Background("Cueline ask input", () =>
        {
            using var w = new FileStream(inWrite!, FileAccess.Write, 1);
            w.Write(utf8.GetBytes(input));   // a program that ends without reading it breaks the pipe: not our error
        });
    }

    static Thread Background(string name, Action work)
    {
        var t = new Thread(() => { try { work(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } }) { IsBackground = true, Name = name };
        t.Start();
        return t;
    }

    /// <summary>What it wrote to its error output (its last 16,000 characters). Call once Output has ended.</summary>
    public string Errors()
    {
        errorReader.Join(1000);
        lock (errors) return errors.ToString();
    }

    public bool WaitForExit(int ms) => WaitForSingleObject(process, ms) == 0;
    public int? ExitCode => WaitForExit(0) && GetExitCodeProcess(process, out var c) ? c : null;

    /// <summary>Ends it and everything it started, now. From any thread, any number of times.</summary>
    public void Kill() => CloseJob();

    void CloseJob()
    {
        lock (gate)
        {
            if (job == IntPtr.Zero) return;
            TerminateJobObject(job, 1);
            CloseHandle(job);
            job = IntPtr.Zero;
        }
    }

    /// <summary>Call from the thread that reads Output, once it is done.</summary>
    public void Dispose()
    {
        Kill();
        Output.Dispose();
        process.Dispose();
    }

    static IntPtr MakeJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job == IntPtr.Zero) throw new Win32Exception();
        var limits = new JobLimits { Flags = KillOnClose };
        if (SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobLimits>())) return job;   // extended limits
        var e = new Win32Exception();
        CloseHandle(job);
        throw e;
    }

    /// <summary>A pipe whose child end can be inherited and whose Cueline end cannot.</summary>
    static void Pipe(out SafeFileHandle read, out SafeFileHandle write, bool childReads)
    {
        var inherit = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Inherit = 1 };
        if (!CreatePipe(out read, out write, ref inherit, 0) || !SetHandleInformation(childReads ? write : read, 1, 0)) throw new Win32Exception();
    }

    /// <summary>Cueline's own environment, for ClaudeLaunch.Environment.</summary>
    public static IEnumerable<KeyValuePair<string, string>> OwnEnvironment() =>
        Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().Select(e => KeyValuePair.Create((string)e.Key, (string?)e.Value ?? ""));

    const int UseStdHandles = 0x100;
    const uint NoWindow = 0x08000000, UnicodeEnvironment = 0x400, ExtendedStartup = 0x80000, KillOnClose = 0x2000;
    static readonly IntPtr HandleList = 0x20002, JobList = 0x2000D;

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes { public int Length; public IntPtr Descriptor; public int Inherit; }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfoEx
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        public short Show, Reserved2Size;
        public IntPtr Reserved2, Input, Output, Error, Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct JobLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern bool CreateProcessW(string app, StringBuilder line, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, uint flags,
        IntPtr environment, string folder, ref StartupInfoEx start, out ProcessInfo info);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref SecurityAttributes security, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(SafeFileHandle h, int mask, int flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, nint size, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)] static extern IntPtr CreateJobObjectW(IntPtr security, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(SafeFileHandle h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeFileHandle h, out int code);
}
