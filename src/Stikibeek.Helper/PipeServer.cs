using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Stikibeek.Helper;

/// <summary>Answers one client until it disconnects.</summary>
static class PipeServer
{
    static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(30);
    static readonly TimeSpan ActionLimit = TimeSpan.FromSeconds(5);

    /// <param name="onlyClient">Full path of the only program allowed to connect, or null for any.</param>
    /// <param name="onlyApps">The only apps whose windows may be used, or null for any.</param>
    public static int Run(string pipeName, string? onlyClient, AdminApps? onlyApps)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!,
            PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));

        using var pipe = NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 1 << 20, security);
        using (var limit = new CancellationTokenSource(ConnectLimit))
        {
            try { pipe.WaitForConnectionAsync(limit.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { return 2; }
        }
        if (onlyClient is not null && !onlyClient.Equals(ClientPath(pipe), StringComparison.OrdinalIgnoreCase))
            return 3;

        // PrintWindow can hang on an unresponsive app and can't be cancelled, so the whole process gives up.
        using var watchdog = new System.Threading.Timer(_ => Environment.Exit(4));
        try
        {
            using var reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);
            using var writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true);
            while (true)
            {
                var action = (HelperAction)reader.ReadByte();
                var window = new IntPtr(reader.ReadInt64());
                var allowed = onlyApps is null || onlyApps.Contains(ProcessPath.OfWindow(window));
                watchdog.Change(ActionLimit, Timeout.InfiniteTimeSpan);
                switch (action)
                {
                    case HelperAction.Print: Print(reader, writer, window, allowed); break;
                    case HelperAction.Move: Move(reader, writer, window, allowed); break;
                    default: return 6;
                }
                watchdog.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                writer.Flush();
            }
        }
        catch (IOException) { return 0; } // The client disconnected.
    }

    static void Print(BinaryReader reader, BinaryWriter writer, IntPtr window, bool allowed)
    {
        var flags = reader.ReadUInt32();
        var (result, width, height, pixels) = allowed ? Printer.Print(window, flags) : (HelperReply.NotAllowed, 0, 0, []);
        writer.Write((int)result);
        writer.Write(width);
        writer.Write(height);
        writer.Write(pixels);
    }

    static void Move(BinaryReader reader, BinaryWriter writer, IntPtr window, bool allowed)
    {
        var kind = (MoveKind)reader.ReadByte();
        var place = new SavedPlacement(
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean());
        writer.Write((int)(!allowed ? HelperReply.NotAllowed
            : WindowMover.Move(window, kind, place) ? HelperReply.Ok : HelperReply.Failed));
    }

    static string? ClientPath(NamedPipeServerStream pipe) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var id) ? ProcessPath.Of(id) : null;

    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint id);
}