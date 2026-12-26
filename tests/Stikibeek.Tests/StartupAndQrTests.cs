using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ZXing;

namespace Stikibeek.Tests;

public sealed class StartupAndQrTests : IDisposable
{
    readonly string root = $@"Software\Stikibeek.Tests\{Guid.NewGuid():N}";
    readonly WindowsStartup startup;

    public StartupAndQrTests() => startup = new WindowsStartup(@"C:\New\Stikibeek.exe", root);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);

    string? Command
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{root}\Run");
            return key?.GetValue("STIKIBEEK") as string;
        }
    }

    [Fact]
    public void Startup_can_be_turned_on_and_off()
    {
        Assert.Equal(StartupState.Off, startup.State);
        startup.Set(true);
        Assert.Equal(StartupState.On, startup.State);
        Assert.Equal("\"C:\\New\\Stikibeek.exe\" --background", Command);
        startup.Set(false);
        startup.Set(false);
        Assert.Equal(StartupState.Off, startup.State);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Turning_it_off_in_windows_settings_is_noticed(byte first, bool blocked)
    {
        startup.Set(true);
        using var key = Registry.CurrentUser.CreateSubKey($@"{root}\Explorer\StartupApproved\Run");
        key.SetValue("STIKIBEEK", new byte[] { first, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        Assert.Equal(blocked ? StartupState.BlockedByWindows : StartupState.On, startup.State);
    }

    [Fact]
    public void Startup_follows_the_app_only_if_the_old_copy_is_gone()
    {
        startup.FollowMove(takeOver: false);
        Assert.Null(Command); // Off stays off.

        new WindowsStartup(@"C:\Gone\Stikibeek.exe", root).Set(true);
        startup.FollowMove(takeOver: false);
        Assert.Contains(@"C:\New\", Command);

        new WindowsStartup(Environment.ProcessPath!, root).Set(true);
        startup.FollowMove(takeOver: false);
        Assert.Contains(Environment.ProcessPath!, Command);
        startup.FollowMove(takeOver: true);
        Assert.Contains(@"C:\New\", Command);

        startup.Set(false);
        startup.FollowMove(takeOver: true);
        Assert.Null(Command);
    }

    [Fact]
    public void Keeping_awake_needs_something_to_share()
    {
        var on = new AppSettings { KeepAwake = true, Apps = [new(Guid.NewGuid(), "Ups", null)] };
        Assert.True(KeepAwake.Wanted(on));
        Assert.False(KeepAwake.Wanted(on with { Paused = true }));
        Assert.False(KeepAwake.Wanted(on with { Apps = [] }));
        Assert.False(KeepAwake.Wanted(on with { KeepAwake = false }));
    }

    [Theory]
    [InlineData("https://pc.tail1234.ts.net/")]
    [InlineData("https://a-rather-long-computer-name.some-long-tailnet-name.ts.net:10000/")]
    public void The_qr_code_reads_back_as_the_address(string address)
    {
        using var picture = QrPicture.Draw(address, 5);
        var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var pixels = new byte[data.Stride * data.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        picture.UnlockBits(data);
        var read = new BarcodeReaderGeneric().Decode(pixels, picture.Width, picture.Height, RGBLuminanceSource.BitmapFormat.BGR32);
        Assert.Equal(address, read?.Text);
    }
}
