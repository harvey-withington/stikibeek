namespace Stikibeek.Helper;

/// <summary>
/// The pipe messages, also compiled into the main app. Every request starts with an action (byte) and a window handle (long).
/// Print adds PrintWindow flags (uint). Its reply is the result (int), width (int), height (int), then
/// width * height * 4 bytes of BGRA when Ok.
/// Move adds a kind (byte) and where the window belongs: left, top, right, bottom (int each), maximized (bool).
/// Its reply is the result (int).
/// </summary>
static class Protocol
{
    public const string AppProgram = "Stikibeek.exe", HelperProgram = "Stikibeek.Helper.exe";
    public const string TaskName = "STIKIBEEK Helper";
    public const int MaxSide = 16384;

    public static string ElevatedPipe(string userSid) => $"Stikibeek.Helper.{userSid}";

    /// <summary>True in Program Files, where only administrators can change files.</summary>
    public static bool IsProtected(string folder) => Path.GetFullPath(folder).StartsWith(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);
}

enum HelperAction : byte { Print, Move }

enum HelperReply { Ok, Failed, Blocked, NotAllowed }