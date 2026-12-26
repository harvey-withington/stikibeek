using System.Diagnostics;

namespace Stikibeek.Helper;

/// <summary>The programs running from the app's folder.</summary>
static class AppFolder
{
    /// <summary>Gives them time to stop by themselves, then stops them, so their files can be replaced.</summary>
    public static void StopAll(string folder, TimeSpan patience)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < patience && Running(folder).Count > 0) Thread.Sleep(200);
        foreach (var process in Running(folder))
        {
            try
            {
                process.Kill();
                process.WaitForExit(5000);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // Already gone.
        }
    }

    static List<Process> Running(string folder) =>
        [.. new[] { Protocol.AppProgram, Protocol.HelperProgram }
            .SelectMany(name => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name)).Select(p => (p, name)))
            .Where(x => x.p.Id != Environment.ProcessId && Path.Combine(folder, x.name)
                .Equals(ProcessPath.Of((uint)x.p.Id), StringComparison.OrdinalIgnoreCase))
            .Select(x => x.p)];
}