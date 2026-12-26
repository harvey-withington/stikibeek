using Microsoft.Win32;
using Stikibeek.Helper;

namespace Stikibeek.Tests;

/// <summary>What the elevated helper may and may not do. Runs its server here, with normal rights.</summary>
[Collection("Real windows")] // One at a time, so they don't disturb each other.
public sealed class HelperRulesTests : IDisposable
{
    readonly string key = $@"Software\Stikibeek.Tests\{Guid.NewGuid():N}";
    readonly AdminApps approved;
    readonly LiveWindow window = new();
    readonly string ourselves = ProcessPath.Of((uint)Environment.ProcessId)!;

    public HelperRulesTests() => approved = new AdminApps(Registry.CurrentUser, key);

    public void Dispose()
    {
        window.Dispose();
        approved.Clear();
    }

    HelperClient Start(string onlyClient)
    {
        var pipe = $"Stikibeek.Tests.{Guid.NewGuid():N}";
        var server = new Thread(() => PipeServer.Run(pipe, onlyClient, approved)) { IsBackground = true };
        var started = false;
        return new HelperClient(() =>
        {
            if (started) return null;
            started = true;
            server.Start();
            return pipe;
        });
    }

    [Fact]
    public void Only_approved_apps_can_be_captured_or_moved()
    {
        using var client = Start(ourselves);
        var place = WindowMover.Read(window.Handle)!;
        Assert.Equal(HelperResult.Unavailable, client.Print(window.Handle, 2).Result);
        Assert.Equal(HelperResult.Unavailable, client.Move(window.Handle, MoveKind.Park, place));
        Assert.False(WindowMover.IsOffScreen(window.Handle));

        Assert.True(approved.Add(ourselves));
        Assert.Equal(HelperResult.Ok, client.Print(window.Handle, 2).Result);
        Assert.Equal(HelperResult.Ok, client.Move(window.Handle, MoveKind.Park, place));
        Assert.True(WindowMover.IsOffScreen(window.Handle));
        Assert.Equal(HelperResult.Ok, client.Move(window.Handle, MoveKind.BackOpen, place));
        Assert.Equal(place, WindowMover.Read(window.Handle));

        Assert.Equal(HelperResult.Failed, client.Move(window.Handle, (MoveKind)200, place));
        Assert.Equal(HelperResult.Unavailable, client.Print(0x7FFFFFF0, 2).Result); // No such window, so no approved app.
    }

    [Fact]
    public void Another_program_is_turned_away()
    {
        approved.Add(ourselves);
        using var client = Start(@"C:\Program Files\STIKIBEEK\Stikibeek.exe");
        Assert.NotEqual(HelperResult.Ok, client.Print(window.Handle, 2).Result);
    }

    [Theory]
    [InlineData("notepad.exe")]
    [InlineData(@"C:\does-not-exist.exe")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("")]
    public void Only_a_real_program_can_be_approved(string program)
    {
        Assert.False(approved.Add(program));
        Assert.False(approved.Contains(program));
    }

    [Fact]
    public void Approval_ignores_case_and_can_be_cleared()
    {
        approved.Add(ourselves);
        Assert.True(approved.Contains(ourselves.ToUpperInvariant()));
        Assert.False(approved.Contains(null));
        approved.Clear();
        Assert.False(approved.Contains(ourselves));
    }

    [Theory]
    [InlineData(@"C:\Program Files\STIKIBEEK\", true)]
    [InlineData(@"C:\Program Files Fake\STIKIBEEK\", false)]
    [InlineData(@"C:\Program Files\..\Users\Public\", false)]
    [InlineData(@"C:\Users\Public\STIKIBEEK\", false)]
    public void Only_program_files_counts_as_protected(string folder, bool expected) =>
        Assert.Equal(expected, Protocol.IsProtected(folder));
}