using System.Runtime.InteropServices;
using System.Security.Principal;
using Stikibeek.Helper;

// Per-monitor DPI awareness, so window sizes are real pixels.
SetProcessDpiAwarenessContext(-4);

return args switch
{
    // Started by the main app, with its own rights, so a hung capture can't hang the app.
    ["--serve", var pipe] => PipeServer.Run(pipe, onlyClient: null, onlyApps: null),
    // Started by the scheduled task, elevated.
    ["--task"] => PipeServer.Run(Protocol.ElevatedPipe(WindowsIdentity.GetCurrent().User!.Value),
        Installer.AllowedClient, AdminApps.Machine),
    ["--register"] => Installer.Register(),
    ["--unregister"] => Installer.Unregister(),
    ["--allow", var program] => Installer.Allow(program),
    // Prints the task definition, so its format can be tested without administrator rights.
    ["--task-xml", var program, var userSid, var file] => WriteTaskXml(program, userSid, file),
    _ => 1
};

static int WriteTaskXml(string program, string userSid, string file)
{
    File.WriteAllText(file, Installer.TaskXml(program, userSid, "LeastPrivilege"), System.Text.Encoding.Unicode);
    return 0;
}

[DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);