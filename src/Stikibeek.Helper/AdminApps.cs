using Microsoft.Win32;

namespace Stikibeek.Helper;

/// <summary>
/// The administrator apps the user has approved. The elevated helper works with no others. The list is where only
/// administrators can change it, but everyone can read it. Also compiled into the main app.
/// </summary>
/// <param name="hive">Tests use their own place.</param>
sealed class AdminApps(RegistryKey hive, string key)
{
    public static readonly AdminApps Machine = new(Registry.LocalMachine, @"SOFTWARE\Stikibeek\AllowedApps");

    public bool Contains(string? program)
    {
        if (program is null) return false;
        using var list = hive.OpenSubKey(key);
        return list?.GetValue(program) is not null;
    }

    /// <summary>Returns false unless this is the full path of a program that exists.</summary>
    /// <exception cref="UnauthorizedAccessException">Not running as administrator.</exception>
    public bool Add(string program)
    {
        if (!Path.IsPathFullyQualified(program) || !File.Exists(program)
            || !Path.GetExtension(program).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        using var list = hive.CreateSubKey(key);
        list.SetValue(Path.GetFullPath(program), 1);
        return true;
    }

    public void Clear() => hive.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
}