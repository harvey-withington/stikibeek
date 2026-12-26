using System.Runtime.InteropServices;

namespace Stikibeek;

/// <summary>Stops the PC from going to sleep by itself. The display can still turn off.</summary>
static class KeepAwake
{
    const uint Continuous = 0x80000000, SystemRequired = 1;

    /// <summary>Windows ties this to the calling thread, so always call it from the UI thread.</summary>
    public static void Set(bool on) => SetThreadExecutionState(on ? Continuous | SystemRequired : Continuous);

    public static bool Wanted(AppSettings settings) => settings is { KeepAwake: true, Paused: false, Apps.Count: > 0 };

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
}
