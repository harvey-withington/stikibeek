using System.Runtime.InteropServices;

namespace Stikibeek;

/// <summary>Conditions that stop Windows from drawing some apps.</summary>
interface IPcState
{
    /// <summary>The session is attached to no screen, for example after closing Remote Desktop.</summary>
    bool Disconnected { get; }
    bool DisplayOff { get; }
}

sealed class PcState : IPcState
{
    const int SessionInfoEx = 25, StateOffset = 12, DisconnectedState = 4, DataOffset = 20;
    const uint UseCallback = 2, SettingChanged = 0x8013;
    static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    readonly Subscription subscription; // Kept so the callback isn't collected.
    volatile bool displayOff;

    public PcState()
    {
        subscription = new Subscription { Callback = OnPower };
        PowerSettingRegisterNotification(DisplayState, UseCallback, subscription, out _);
    }

    public bool DisplayOff => displayOff;

    public bool Disconnected
    {
        get
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1, SessionInfoEx, out var buffer, out _)) return false;
            try { return Marshal.ReadInt32(buffer, StateOffset) == DisconnectedState; }
            finally { WTSFreeMemory(buffer); }
        }
    }

    uint OnPower(IntPtr context, uint type, IntPtr setting)
    {
        if (type == SettingChanged) displayOff = Marshal.ReadInt32(setting, DataOffset) == 0;
        return 0;
    }

    delegate uint PowerCallback(IntPtr context, uint type, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)]
    struct Subscription { public PowerCallback Callback; public IntPtr Context; }

    [DllImport("powrprof.dll")]
    static extern uint PowerSettingRegisterNotification(in Guid setting, uint flags, in Subscription recipient, out IntPtr handle);
    [DllImport("wtsapi32.dll")]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);
}
