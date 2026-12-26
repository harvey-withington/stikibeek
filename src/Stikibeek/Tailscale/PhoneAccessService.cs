using System.Text.RegularExpressions;

namespace Stikibeek;

/// <summary>Watches and sets up the Tailscale serve entry for the phone page.</summary>
/// <param name="reach">Requests the address the way a phone would, and says whether our page answered.</param>
sealed partial class PhoneAccessService(
    SettingsStore settings, ITailscaleCli cli, Func<Uri, CancellationToken, Task<bool>> reach)
{
    static readonly TimeSpan StatusLimit = TimeSpan.FromSeconds(15);
    // Tailscale may wait for approval in the browser, then needs time to get a certificate.
    static readonly TimeSpan SetUpLimit = TimeSpan.FromMinutes(10), FirstReachLimit = TimeSpan.FromSeconds(60);

    readonly SemaphoreSlim gate = new(1, 1);

    public PhoneAccess Access { get; private set; } = new(PhoneState.Checking);

    /// <summary>May be raised on any thread.</summary>
    public event Action? Changed;

    /// <summary>Does nothing if a check or setup is already running.</summary>
    public async Task RefreshAsync(bool checkAddress, CancellationToken cancel)
    {
        if (!await gate.WaitAsync(0, cancel)) return;
        try
        {
            var access = await ReadAsync(cancel);
            if (access.State == PhoneState.Working)
            {
                var reachable = checkAddress ? await ReachAsync(access.Address!, StatusLimit, cancel)
                    : access.Address == Access.Address ? Access.Reachable : null;
                access = access with { Reachable = reachable };
            }
            Publish(access);
        }
        finally { gate.Release(); }
    }

    /// <summary>Creates or repairs our entry. Never touches an entry this app didn't create.</summary>
    /// <param name="onApproval">Called with a link if Tailscale wants the user to allow this first.</param>
    /// <returns>What Tailscale said if it failed, or null.</returns>
    public async Task<string?> SetUpAsync(Action<Uri> onApproval, CancellationToken cancel)
    {
        await gate.WaitAsync(cancel);
        try
        {
            // Look again right before changing anything, in case another program has added an entry.
            var before = await ReadAsync(cancel);
            Publish(before);
            if (before.State is not (PhoneState.NotSetUp or PhoneState.NeedsRepair)) return null;

            var entry = new ServeEntry(before.HttpsPort, PhoneAccess.Target(settings.Current.Port));
            var result = await RunLimitedAsync(SetUpArguments(entry), SetUpLimit, cancel, line =>
            {
                if (ApprovalLink(line) is { } link) onApproval(link);
            });
            var after = await ReadAsync(cancel);
            if (after.State != PhoneState.Working)
            {
                Publish(after);
                return result is null ? Strings.Access_Setup_TimedOut : $"{result.Error}{result.Output}".Trim();
            }
            settings.Update(s => s with { Serve = entry });
            Publish(after);
            Publish(after with { Reachable = await ReachAsync(after.Address!, FirstReachLimit, cancel) });
            return null;
        }
        finally { gate.Release(); }
    }

    /// <summary>Removes the entry this app created, if it is still exactly as we made it. Leaves every other entry.</summary>
    public async Task RemoveAsync(CancellationToken cancel)
    {
        if (settings.Current.Serve is not { } entry || !cli.Installed) return;
        await gate.WaitAsync(cancel);
        try
        {
            // Look right before changing anything.
            var status = await RunLimitedAsync(["status", "--json"], StatusLimit, cancel);
            var serve = await RunLimitedAsync(["serve", "status", "--json"], StatusLimit, cancel);
            if (status is null || serve is not { ExitCode: 0 } || !PhoneAccess.IsUntouched(status.Output, serve.Output, entry)) return;
            var result = await RunLimitedAsync(RemoveArguments(entry), StatusLimit, cancel);
            if (result is { ExitCode: 0 }) settings.Update(s => s with { Serve = null });
        }
        finally { gate.Release(); }
    }

    public static string[] RemoveArguments(ServeEntry entry) => ["serve", $"--https={entry.HttpsPort}", "off"];

    public static string[] SetUpArguments(ServeEntry entry) =>
        ["serve", "--bg", $"--https={entry.HttpsPort}", entry.Target];

    /// <summary>Accepts only Tailscale's own site, because the link is opened in the browser.</summary>
    public static Uri? ApprovalLink(string line) =>
        LinkPattern().Match(line) is { Success: true } match && Uri.TryCreate(match.Value, UriKind.Absolute, out var link)
        && link.Host == "login.tailscale.com" ? link : null;

    [GeneratedRegex(@"https://login\.tailscale\.com/\S+")]
    private static partial Regex LinkPattern();

    async Task<PhoneAccess> ReadAsync(CancellationToken cancel)
    {
        if (!cli.Installed) return new(PhoneState.NotInstalled);
        var status = await RunLimitedAsync(["status", "--json"], StatusLimit, cancel);
        // It fails when the Tailscale service isn't running.
        if (status is null || status.Output.Length == 0) return new(PhoneState.NotRunning);
        var serve = await RunLimitedAsync(["serve", "status", "--json"], StatusLimit, cancel);
        // Without knowing what is there, it isn't safe to offer setup, except when Tailscale isn't running anyway.
        var known = serve is { ExitCode: 0 };
        var access = PhoneAccess.Read(status.Output, known ? serve!.Output : "", settings.Current.Port, settings.Current.Serve);
        return known || access.State is PhoneState.NotRunning or PhoneState.SignedOut ? access : new(PhoneState.Unreadable);
    }

    /// <summary>Returns null if the command took too long.</summary>
    async Task<CommandResult?> RunLimitedAsync(string[] arguments, TimeSpan time, CancellationToken cancel, Action<string>? onLine = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(time);
        try { return await cli.RunAsync(arguments, onLine, limit.Token); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return null; }
    }

    async Task<bool> ReachAsync(Uri address, TimeSpan time, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(time);
        try { return await reach(address, limit.Token); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return false; }
    }

    void Publish(PhoneAccess access)
    {
        if (access == Access) return;
        Access = access;
        Changed?.Invoke();
    }
}
