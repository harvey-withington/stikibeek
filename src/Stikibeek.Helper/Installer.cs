using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace Stikibeek.Helper;

/// <summary>
/// Registers a task that lets the user start this helper elevated without another prompt. Run by the app's
/// installer, which has already copied everything to Program Files, where only administrators can change it.
/// </summary>
static class Installer
{
    const int NotAdministrator = 5, WrongFolder = 7, NotAnApp = 8;

    public static string AllowedClient => Path.Combine(AppContext.BaseDirectory, Protocol.AppProgram);

    public static int Register()
    {
        if (!Environment.IsPrivilegedProcess) return NotAdministrator;
        // Anywhere else, any program could replace this file and gain administrator rights.
        if (!Protocol.IsProtected(AppContext.BaseDirectory)) return WrongFolder;

        var xml = Path.Combine(AppContext.BaseDirectory, "task.xml");
        File.WriteAllText(xml, TaskXml(Environment.ProcessPath!, WindowsIdentity.GetCurrent().User!.Value, "HighestAvailable"),
            Encoding.Unicode);
        try { return Schtasks("/create", "/tn", Protocol.TaskName, "/xml", xml, "/f"); }
        finally { File.Delete(xml); }
    }

    public static int Unregister()
    {
        if (!Environment.IsPrivilegedProcess) return NotAdministrator;
        AdminApps.Machine.Clear();
        Schtasks("/end", "/tn", Protocol.TaskName);
        return Schtasks("/delete", "/tn", Protocol.TaskName, "/f");
    }

    /// <summary>Adds one app to the list the elevated helper may work with.</summary>
    public static int Allow(string program) =>
        !Environment.IsPrivilegedProcess ? NotAdministrator : AdminApps.Machine.Add(program) ? 0 : NotAnApp;

    /// <summary>The security descriptor lets the user run the task, but not change it.</summary>
    public static string TaskXml(string program, string userSid, string runLevel) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Description>Captures and reopens windows of the administrator apps you approved in STIKIBEEK.</Description>
            <SecurityDescriptor>D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;{userSid})</SecurityDescriptor>
          </RegistrationInfo>
          <Principals>
            <Principal id="Author">
              <UserId>{userSid}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>{runLevel}</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{SecurityElement.Escape(program)}</Command>
              <Arguments>--task</Arguments>
            </Exec>
          </Actions>
        </Task>
        """;

    static int Schtasks(params string[] arguments)
    {
        var program = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { CreateNoWindow = true })!;
        process.WaitForExit();
        return process.ExitCode;
    }
}