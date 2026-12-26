using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Stikibeek.Helper;

namespace Stikibeek;

enum Approval { Done, Declined, Failed }

/// <summary>Starts the normal helper and the elevated one, and asks the user to approve administrator apps.</summary>
static class HelperLauncher
{
    const int UserDeclined = 1223;

    static readonly string HelperProgram = Path.Combine(AppContext.BaseDirectory, Protocol.HelperProgram);

    /// <summary>The elevated helper works only for the installed app, not for a copy the user could have changed.</summary>
    public static bool Installed { get; } = Protocol.IsProtected(AppContext.BaseDirectory);

    public static string? StartNormal() => StartNormal(HelperProgram);

    public static string? StartNormal(string program)
    {
        var pipe = $"Stikibeek.{Guid.NewGuid():N}";
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, ["--serve", pipe]) { UseShellExecute = false });
            return pipe;
        }
        catch (Win32Exception) { return null; }
    }

    public static string? StartElevated()
    {
        if (!Installed) return null;
        var schtasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        using var process = Process.Start(new ProcessStartInfo(schtasks, ["/run", "/tn", Protocol.TaskName])
            { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        return process.ExitCode == 0 ? Protocol.ElevatedPipe(WindowsIdentity.GetCurrent().User!.Value) : null;
    }

    /// <summary>Shows one Windows administrator prompt, to approve one app. Blocks until the user answers.</summary>
    public static Approval Approve(string program)
    {
        try
        {
            var start = new ProcessStartInfo(HelperProgram, ["--allow", program]) { UseShellExecute = true, Verb = "runas" };
            using var process = Process.Start(start)!;
            process.WaitForExit();
            return process.ExitCode == 0 && AdminApps.Machine.Contains(program) ? Approval.Done : Approval.Failed;
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == UserDeclined ? Approval.Declined : Approval.Failed;
        }
    }
}