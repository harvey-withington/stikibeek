// Size and idle-cost measurement only: a tray icon plus a loopback web server.
static class Program
{
    [STAThread]
    static void Main()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:8797");
        var app = builder.Build();
        app.MapGet("/", () => "ok");
        app.Start();
        using var icon = new NotifyIcon { Icon = SystemIcons.Application, Text = "Stack test", Visible = true };
        Application.Run();
    }
}
