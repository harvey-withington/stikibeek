using System.Drawing;

namespace Stikibeek.Tests;

public sealed class AppIconTests
{
    static readonly string Checked = Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\..\src\Stikibeek\Stikibeek.ico");

    /// <summary>After changing the drawing, run this with STIKIBEEK_WRITE_ICON=1 to replace the file.</summary>
    [Fact]
    public void The_program_icon_has_every_size()
    {
        if (Environment.GetEnvironmentVariable("STIKIBEEK_WRITE_ICON") == "1") AppIcon.WriteProgramIcon(Checked);
        foreach (var size in new[] { 16, 32, 48 })
        {
            using var icon = new Icon(Checked, size, size);
            Assert.Equal(size, icon.Width);
        }
    }
}