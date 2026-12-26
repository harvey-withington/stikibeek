using System.Security.Principal;
using Microsoft.Win32;

namespace Stikibeek.Helper;

/// <summary>
/// How the app, the installer and the updater talk to a running copy of the app. The names are global, because the
/// updater runs outside the user's session. Also compiled into the main app.
/// </summary>
static class AppSignals
{
    static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(20);
    const string MachineKey = @"SOFTWARE\Stikibeek", UserValue = "User";

    /// <summary>Held while a copy is running.</summary>
    public static string Instance(string sid) => $@"Global\Stikibeek.Instance.{sid}";
    public static string ShowSettings(string sid) => $@"Global\Stikibeek.ShowSettings.{sid}";
    public static string Exit(string sid) => $@"Global\Stikibeek.Exit.{sid}";
    /// <summary>Set once the running copy serves its page.</summary>
    public static string Ready(string sid) => $@"Global\Stikibeek.Ready.{sid}";

    /// <summary>The user the app belongs to: ourselves, or the one who installed it when Windows itself runs the updater.</summary>
    public static string User
    {
        get
        {
            using var me = WindowsIdentity.GetCurrent();
            if (!me.IsSystem) return me.User!.Value;
            using var key = Registry.LocalMachine.OpenSubKey(MachineKey);
            return key?.GetValue(UserValue) as string ?? throw new InvalidOperationException("Not installed.");
        }
    }

    /// <summary>Call as administrator, when installing.</summary>
    public static void RememberUser()
    {
        var user = User;
        using var key = Registry.LocalMachine.CreateSubKey(MachineKey);
        key.SetValue(UserValue, user);
    }

    public static void ForgetMachine() => Registry.LocalMachine.DeleteSubKeyTree(MachineKey, throwOnMissingSubKey: false);

    public static bool IsRunning(string sid)
    {
        if (!Mutex.TryOpenExisting(Instance(sid), out var instance)) return false;
        instance.Dispose();
        return true;
    }

    public static bool IsReady(string sid)
    {
        if (!EventWaitHandle.TryOpenExisting(Ready(sid), out var ready)) return false;
        using (ready) return ready.WaitOne(0);
    }

    /// <summary>Lets a running copy put windows back and stop. Returns false if it is still running after a while.</summary>
    public static bool AskToExit(string sid)
    {
        if (!Mutex.TryOpenExisting(Instance(sid), out var instance)) return true;
        using (instance)
        {
            if (EventWaitHandle.TryOpenExisting(Exit(sid), out var exit)) using (exit) exit.Set();
            try
            {
                if (!instance.WaitOne(ExitLimit)) return false;
            }
            catch (AbandonedMutexException) { } // It stopped without letting go, which is just as good.
            instance.ReleaseMutex();
            return true;
        }
    }
}