using System.ComponentModel;
using System.Diagnostics;

namespace Stikibeek;

static class Shell
{
    /// <summary>Opens a program, web page or Windows settings page. Returns false if Windows can't.</summary>
    public static bool Open(string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception) { return false; }
    }
}
