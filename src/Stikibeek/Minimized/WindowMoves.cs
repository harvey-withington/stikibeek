using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>Moves windows, with whatever rights the app they belong to needs.</summary>
interface IWindowMoves
{
    /// <summary>False for an administrator app that the user hasn't approved.</summary>
    bool CanMove(WindowInfo window);
    bool Move(IntPtr window, string? program, MoveKind kind, SavedPlacement place);
}

/// <summary>Windows doesn't let us move the windows of administrator apps, so the elevated helper does it.</summary>
sealed class WindowMoves(HelperClient elevated) : IWindowMoves
{
    public bool CanMove(WindowInfo window) => !window.Elevated || UsesHelper(window.Path);

    public bool Move(IntPtr window, string? program, MoveKind kind, SavedPlacement place) => UsesHelper(program)
        ? elevated.Move(window, kind, place) == HelperResult.Ok
        : WindowMover.Move(window, kind, place);

    static bool UsesHelper(string? program) => HelperLauncher.Installed && AdminApps.Machine.Contains(program);
}