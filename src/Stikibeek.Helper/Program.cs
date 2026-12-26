using System.Runtime.InteropServices;
using Stikibeek.Helper;

// Per-monitor DPI awareness, so window sizes are real pixels.
SetProcessDpiAwarenessContext(-4);

return args switch
{
    // Started by the main app, with its own rights, so a hung capture can't hang the app.
    ["--serve", var pipe] => PipeServer.Run(pipe, onlyClient: null, onlyApps: null),
    // Started by the scheduled tasks.
    ["--task"] => PipeServer.Run(Protocol.ElevatedPipe(AppSignals.User), Installer.AllowedClient, AdminApps.Machine),
    ["--update"] => Installer.StartUpdate(),
    ["--apply-update"] => Installer.ApplyUpdate(),
    // Started by the installer.
    ["--stop-app"] => Installer.StopApp(),
    ["--register"] => Installer.Register(),
    ["--unregister"] => Installer.Unregister(),
    // Started by the main app, with an administrator prompt.
    ["--allow", var program] => Installer.Allow(program),
    _ => 1
};

[DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);