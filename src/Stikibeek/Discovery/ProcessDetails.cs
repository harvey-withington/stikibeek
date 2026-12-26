using System.Runtime.InteropServices;
using Stikibeek.Helper;

namespace Stikibeek;

sealed record ProcessDetails(string Name, string Path, bool Elevated)
{
    const uint QueryLimited = 0x1000, TokenQuery = 8;
    const int IntegrityLevel = 25, HighIntegrity = 0x3000, BufferSize = 256;

    /// <summary>Returns null if the process has already exited or can't be identified.</summary>
    public static ProcessDetails? Read(uint id)
    {
        if (ProcessPath.Of(id) is not { } path) return null;
        var process = Native.OpenProcess(QueryLimited, false, id);
        if (process == IntPtr.Zero) return null;
        try { return new ProcessDetails(System.IO.Path.GetFileNameWithoutExtension(path), path, IsElevated(process)); }
        finally { Native.CloseHandle(process); }
    }

    static bool IsElevated(IntPtr process)
    {
        // If Windows won't even let us read the token, the process has more rights than we do.
        if (!Native.OpenProcessToken(process, TokenQuery, out var token)) return true;
        var buffer = Marshal.AllocHGlobal(BufferSize);
        try
        {
            if (!Native.GetTokenInformation(token, IntegrityLevel, buffer, BufferSize, out _)) return true;
            var sid = Marshal.ReadIntPtr(buffer);
            var last = (uint)(Marshal.ReadByte(Native.GetSidSubAuthorityCount(sid)) - 1);
            return Marshal.ReadInt32(Native.GetSidSubAuthority(sid, last)) >= HighIntegrity;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            Native.CloseHandle(token);
        }
    }
}
