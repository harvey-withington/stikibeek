using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Stikibeek;

sealed record CommandResult(int ExitCode, string Output, string Error);

interface ITailscaleCli
{
    bool Installed { get; }

    /// <param name="onLine">Called for each line as it arrives, because some commands wait for the user.</param>
    /// <exception cref="OperationCanceledException">Cancelled. The command has been stopped.</exception>
    Task<CommandResult> RunAsync(string[] arguments, Action<string>? onLine, CancellationToken cancel);
}

/// <summary>Runs the installed tailscale.exe without a console window.</summary>
sealed class TailscaleCli : ITailscaleCli
{
    static readonly string DefaultFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale");

    public bool Installed => Find("tailscale.exe") is not null;

    /// <summary>Opens Tailscale's own tray app, where the user signs in or connects.</summary>
    public static bool OpenApp() => Find("tailscale-ipn.exe") is { } app && Shell.Open(app);

    static string? Find(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(f => f.Trim('"', ' ')).Where(Path.IsPathFullyQualified)
            .Prepend(DefaultFolder)
            .Select(f => Path.Combine(f, program)).FirstOrDefault(File.Exists);

    public async Task<CommandResult> RunAsync(string[] arguments, Action<string>? onLine, CancellationToken cancel)
    {
        if (Find("tailscale.exe") is not { } program) return new(-1, "", "");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            }
        };
        try { process.Start(); }
        catch (Win32Exception e) { return new(-1, "", e.Message); }
        process.StandardInput.Close();
        var output = ReadAsync(process.StandardOutput, onLine);
        var error = ReadAsync(process.StandardError, onLine);
        try { await process.WaitForExitAsync(cancel); }
        catch (OperationCanceledException)
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { } // It finished just now.
            throw;
        }
        return new(process.ExitCode, await output, await error);
    }

    static async Task<string> ReadAsync(StreamReader reader, Action<string>? onLine)
    {
        var all = new StringBuilder();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            all.AppendLine(line);
            onLine?.Invoke(line);
        }
        return all.ToString();
    }
}
