using System.Diagnostics;
using System.Security;
using System.Text;

namespace Stikibeek.Helper;

/// <summary>Who a task runs as.</summary>
enum TaskRights { User, UserAsAdministrator, Windows }

/// <summary>
/// The scheduled tasks that let the app do a few fixed things without a prompt. The user may start them, but only an
/// administrator can change them. Also compiled into the main app.
/// </summary>
static class Tasks
{
    public const string Helper = "STIKIBEEK Helper", Start = "STIKIBEEK Start", Update = "STIKIBEEK Update";
    public static readonly string[] All = [Helper, Start, Update];

    /// <summary>Returns false if there is no such task, or it couldn't start.</summary>
    public static bool Run(string task) => Schtasks("/run", "/tn", task) == 0;

    public static void Create(string task, string program, string argument, string userSid, TaskRights rights, string folder)
    {
        var xml = Path.Combine(folder, "task.xml");
        File.WriteAllText(xml, Xml(program, argument, userSid, rights), Encoding.Unicode);
        try
        {
            if (Schtasks("/create", "/tn", task, "/xml", xml, "/f") != 0) throw new IOException($"Could not create the task {task}.");
        }
        finally { File.Delete(xml); }
    }

    public static void Delete(string task)
    {
        Schtasks("/end", "/tn", task);
        Schtasks("/delete", "/tn", task, "/f");
    }

    public static string Xml(string program, string argument, string userSid, TaskRights rights) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Description>Part of STIKIBEEK. Removed when it is uninstalled.</Description>
            <SecurityDescriptor>D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;{userSid})</SecurityDescriptor>
          </RegistrationInfo>
          <Principals>
            <Principal id="Author">
              {(rights == TaskRights.Windows ? "<UserId>S-1-5-18</UserId>"
                  : $"<UserId>{userSid}</UserId><LogonType>InteractiveToken</LogonType>")}
              <RunLevel>{(rights == TaskRights.User ? "LeastPrivilege" : "HighestAvailable")}</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>5</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{SecurityElement.Escape(program)}</Command>
              <Arguments>{argument}</Arguments>
            </Exec>
          </Actions>
        </Task>
        """;

    static int Schtasks(params string[] arguments)
    {
        var program = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        return process.ExitCode;
    }
}