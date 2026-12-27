namespace Stikibeek.Tests;

public sealed class SettingsAndRegistryTests : IDisposable
{
    readonly TempFolder folder = new();
    readonly FakeWindows windows = new();

    public void Dispose() => folder.Dispose();

    string FileNamed(string name) => Path.Combine(folder.Path, name);

    [Fact]
    public void Registered_apps_survive_a_restart()
    {
        var window = FakeWindows.Window(1, @"C:\Apps\Ups.exe");
        new AppRegistry(new SettingsStore(folder.Path), windows).Register(window);

        var app = Assert.Single(new SettingsStore(folder.Path).Current.Apps);
        Assert.Equal(@"C:\Apps\Ups.exe", app.Path);
    }

    [Fact]
    public void The_appearance_follows_windows_until_the_user_chooses()
    {
        var store = new SettingsStore(folder.Path);
        Assert.Equal(SystemColorMode.System, Theme.ModeFor(store.Current.Appearance));
        store.Update(s => s with { Appearance = Stikibeek.Appearance.Light });
        Assert.Equal(SystemColorMode.Classic, Theme.ModeFor(new SettingsStore(folder.Path).Current.Appearance));
    }

    [Fact]
    public void Prototype_choices_are_imported_and_learn_their_path()
    {
        File.WriteAllText(FileNamed("apps.json"), """["PowerManager","powermanager"," "]""");
        var settings = new SettingsStore(folder.Path);
        var registry = new AppRegistry(settings, windows);
        Assert.Null(Assert.Single(settings.Current.Apps).Path);

        windows.Open.Add(FakeWindows.Window(1, @"C:\Rich\PowerManager.exe"));
        Assert.Single(registry.Shared());
        registry.LearnPaths(windows.List());
        Assert.Equal(@"C:\Rich\PowerManager.exe", settings.Current.Apps[0].Path);

        // The same name in another folder no longer matches.
        windows.Open.Add(FakeWindows.Window(2, @"C:\Other\PowerManager.exe"));
        Assert.Equal(1, Assert.Single(registry.Shared()).Handle);
    }

    [Fact]
    public void Prototype_choices_are_not_imported_again_once_settings_exist()
    {
        File.WriteAllText(FileNamed("apps.json"), """["Old"]""");
        var settings = new SettingsStore(folder.Path);
        new AppRegistry(settings, windows).Unregister(settings.Current.Apps[0].Id);
        Assert.Empty(new SettingsStore(folder.Path).Current.Apps);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"Version":99}""")]
    [InlineData("""{"Version":1,"Apps":null}""")]
    public void Damaged_settings_are_kept_and_replaced(string content)
    {
        File.WriteAllText(FileNamed("settings.json"), content);
        var settings = new SettingsStore(folder.Path);
        Assert.True(settings.WasDamaged);
        Assert.Empty(settings.Current.Apps);
        Assert.Equal(content, File.ReadAllText(FileNamed("settings.json.damaged")));
    }

    [Fact]
    public void Every_window_of_an_app_is_shared_even_without_a_title()
    {
        var settings = new SettingsStore(folder.Path);
        var registry = new AppRegistry(settings, windows);
        windows.Open.AddRange([
            FakeWindows.Window(1, @"C:\Apps\Ups.exe"), FakeWindows.Window(2, @"c:\apps\UPS.EXE", "Log"),
            FakeWindows.Window(3, @"C:\Apps\Bank.exe", "Private")]);
        registry.Register(windows.Open[0]);
        registry.Register(windows.Open[1]);

        Assert.Single(settings.Current.Apps);
        Assert.Equal([1, 2], registry.Shared().Select(w => (int)w.Handle));
        Assert.Null(registry.FindShared(3));

        windows.Open.Clear();
        Assert.Equal("Ups", Assert.Single(registry.WithoutWindow(registry.Shared())).ProcessName);
    }

    [Fact]
    public void Every_capture_status_has_words_for_the_phone_and_for_settings()
    {
        foreach (var status in Enum.GetValues<CaptureStatus>().Where(s => s != CaptureStatus.Ok))
        {
            Assert.False(string.IsNullOrEmpty(Strings.ResourceManager.GetString($"Phone_status_{status}")), status.ToString());
            Assert.False(string.IsNullOrEmpty(Strings.ResourceManager.GetString($"Row_{status}")), status.ToString());
        }
    }
}
