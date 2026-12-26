using System.IO.Pipes;
using System.Text;
using Stikibeek.Helper;

namespace Stikibeek;

enum HelperResult { Ok, Failed, Blocked, TimedOut, Unavailable }

/// <summary>
/// Asks a helper process to take pictures or move windows, starting it when needed. The helper stops itself if an app hangs,
/// which shows up here as a broken pipe. It also stops when we disconnect, which happens after a quiet minute.
/// </summary>
sealed class HelperClient : IDisposable
{
    static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(1);
    const int ConnectMilliseconds = 8000;

    readonly Lock gate = new();
    readonly Func<string?> start;
    readonly System.Threading.Timer idle;
    NamedPipeClientStream? pipe;

    /// <param name="start">Starts a helper and returns its pipe name, or null if that isn't possible.</param>
    public HelperClient(Func<string?> start)
    {
        this.start = start;
        idle = new(_ => Disconnect());
    }

    public (HelperResult Result, RawImage? Image) Print(IntPtr window, uint flags)
    {
        RawImage? image = null;
        var result = Ask(HelperAction.Print, window, writer => writer.Write(flags), reader =>
        {
            var reply = (HelperReply)reader.ReadInt32();
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            if (reply != HelperReply.Ok) return reply;
            if (width is <= 0 or > Protocol.MaxSide || height is <= 0 or > Protocol.MaxSide) throw new InvalidDataException();
            var pixels = new byte[width * height * 4];
            reader.BaseStream.ReadExactly(pixels);
            image = new RawImage(width, height, pixels);
            return reply;
        });
        return (result, image);
    }

    public HelperResult Move(IntPtr window, MoveKind kind, SavedPlacement place) => Ask(HelperAction.Move, window, writer =>
    {
        writer.Write((byte)kind);
        writer.Write(place.Left);
        writer.Write(place.Top);
        writer.Write(place.Right);
        writer.Write(place.Bottom);
        writer.Write(place.Maximized);
    }, reader => (HelperReply)reader.ReadInt32());

    HelperResult Ask(HelperAction action, IntPtr window, Action<BinaryWriter> request, Func<BinaryReader, HelperReply> reply)
    {
        lock (gate)
        {
            idle.Change(IdleLimit, Timeout.InfiniteTimeSpan);
            if (!Connect()) return HelperResult.Unavailable;
            try
            {
                using var writer = new BinaryWriter(pipe!, Encoding.UTF8, leaveOpen: true);
                writer.Write((byte)action);
                writer.Write(window.ToInt64());
                request(writer);
                writer.Flush();
                using var reader = new BinaryReader(pipe!, Encoding.UTF8, leaveOpen: true);
                return reply(reader) switch
                {
                    HelperReply.Ok => HelperResult.Ok,
                    HelperReply.Blocked => HelperResult.Blocked,
                    HelperReply.NotAllowed => HelperResult.Unavailable,
                    _ => HelperResult.Failed
                };
            }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                Close();
                return HelperResult.TimedOut;
            }
        }
    }

    bool Connect()
    {
        if (pipe is { IsConnected: true }) return true;
        Close();
        if (start() is not { } name) return false;
        var next = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        try
        {
            next.Connect(ConnectMilliseconds);
            pipe = next;
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            next.Dispose();
            return false;
        }
    }

    void Disconnect() { lock (gate) Close(); }

    void Close()
    {
        pipe?.Dispose();
        pipe = null;
    }

    public void Dispose()
    {
        idle.Dispose();
        Disconnect();
    }
}
