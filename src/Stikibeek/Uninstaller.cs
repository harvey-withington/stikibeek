using System.Security;

namespace Stikibeek;

/// <summary>
/// Undoes what the app changed outside its own folders. Settings are left for the installer to ask about.
/// Moved windows are already back, because the app puts them back when it exits.
/// </summary>
static class Uninstaller
{
    static readonly TimeSpan TailscaleLimit = TimeSpan.FromSeconds(30);

    public static void CleanUp(string settingsFolder)
    {
        try { new WindowsStartup(Environment.ProcessPath!).Set(false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Windows skips startup entries whose program is gone.
        }
        using var limit = new CancellationTokenSource(TailscaleLimit);
        var phone = new PhoneAccessService(new SettingsStore(settingsFolder), new TailscaleCli(), (_, _) => Task.FromResult(false));
        try { Task.Run(() => phone.RemoveAsync(limit.Token)).GetAwaiter().GetResult(); }
        catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            // The entry then leads nowhere, and nothing is exposed.
        }
    }
}