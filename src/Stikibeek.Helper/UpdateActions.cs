using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Stikibeek.Helper;

/// <summary>The real thing. Runs as Windows itself, from a copy in the update folder, so the installer can replace the helper.</summary>
/// <param name="app">The app's folder in Program Files.</param>
/// <param name="hive">Tests use their own place.</param>
sealed class UpdateActions(string app, RegistryKey hive) : IUpdateActions, IDisposable
{
    // Where Windows lists the app. The id is AppId in installer\Stikibeek.iss.
    public const string InstalledApps = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6E0B6E0C-52B6-4B0E-9C39-5B7C6D0F4A11}_is1";
    static readonly TimeSpan InstallLimit = TimeSpan.FromMinutes(5), StopLimit = TimeSpan.FromSeconds(10);

    readonly HttpClient http = Releases.NewClient();
    readonly string user = AppSignals.User;
    readonly string folder = UpdateStatus.Folder(app);

    string Previous => Path.Combine(folder, "previous");
    string Setup => Path.Combine(folder, Releases.SetupName);

    public Version Installed
    {
        get
        {
            var info = FileVersionInfo.GetVersionInfo(Path.Combine(app, Protocol.AppProgram));
            return new(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        }
    }

    public bool AppRunning => AppSignals.IsRunning(user);
    public bool AppReady => AppSignals.IsReady(user);

    public Release? FindNewest() => Releases.FindNewestAsync(http, CancellationToken.None).GetAwaiter().GetResult();

    public string? Download(Release release)
    {
        var expected = Releases.HashOf(Releases.SetupName, http.GetStringAsync(release.Checksums).GetAwaiter().GetResult());
        using (var from = http.GetStreamAsync(release.Setup).GetAwaiter().GetResult())
        using (var to = File.Create(Setup)) from.CopyTo(to);
        using var file = File.OpenRead(Setup);
        return expected == Convert.ToHexString(SHA256.HashData(file)) ? Setup : null;
    }

    public void Backup()
    {
        if (Directory.Exists(Previous)) Directory.Delete(Previous, recursive: true);
        Copy(app, Previous, skip: folder);
    }

    public void Restore()
    {
        Copy(Previous, app, skip: null);
        using var listed = hive.OpenSubKey(InstalledApps, writable: true);
        listed?.SetValue("DisplayVersion", $"{Installed}.0"); // The installer had put the new version there.
    }

    static void Copy(string from, string to, string? skip)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        foreach (var inner in Directory.EnumerateDirectories(from))
            if (!inner.Equals(skip, StringComparison.OrdinalIgnoreCase)) Copy(inner, Path.Combine(to, Path.GetFileName(inner)), skip);
    }

    public bool Install(string setup)
    {
        using var process = Process.Start(new ProcessStartInfo(setup, ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE"]))!;
        if (process.WaitForExit(InstallLimit)) return process.ExitCode == 0;
        process.Kill(entireProcessTree: true);
        return false;
    }

    public void StartApp() => Tasks.Run(Tasks.Start);

    public void StopApp()
    {
        AppSignals.AskToExit(user);
        AppFolder.StopAll(app, StopLimit);
    }

    public void Report(UpdateStep step, Version version) => new UpdateStatus(step, version).Write(folder);

    public void CleanUp()
    {
        File.Delete(Setup);
        if (Directory.Exists(Previous)) Directory.Delete(Previous, recursive: true);
    }

    public void Wait(TimeSpan time) => Thread.Sleep(time);

    public void Dispose() => http.Dispose();
}