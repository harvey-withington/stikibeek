namespace Stikibeek.Tests;

public sealed class PairingTests : IDisposable
{
    readonly TempFolder folder = new();
    readonly ManualClock clock = new();
    readonly SettingsStore settings;
    readonly Pairing pairing;

    public PairingTests()
    {
        settings = new SettingsStore(folder.Path);
        pairing = new Pairing(settings, clock);
    }

    public void Dispose() => folder.Dispose();

    string AskWithCode(string name = "Phone")
    {
        pairing.Start();
        return pairing.Ask(pairing.Code!.Value, name)!;
    }

    [Fact]
    public void A_code_works_once()
    {
        pairing.Start();
        var code = pairing.Code!.Value;
        Assert.NotNull(pairing.Ask(code, "Phone"));
        Assert.Null(pairing.Code);
        Assert.Null(pairing.Ask(code, "Another"));
        Assert.Equal("Phone", pairing.Waiting!.Name);
    }

    [Fact]
    public void A_code_can_be_typed_in_any_case_with_a_dash()
    {
        pairing.Start();
        var code = pairing.Code!.Value.ToLowerInvariant();
        Assert.NotNull(pairing.Ask($" {code[..4]}-{code[4..]} ", "Phone"));
    }

    [Fact]
    public void Codes_and_waiting_phones_expire()
    {
        pairing.Start();
        var code = pairing.Code!.Value;
        clock.Now += Pairing.CodeLife;
        Assert.Null(pairing.Ask(code, "Phone"));

        var key = AskWithCode();
        var id = pairing.Waiting!.Id;
        clock.Now += Pairing.CodeLife;
        Assert.Equal(Standing.Unknown, pairing.StandingOf(key));
        Assert.False(pairing.Allow(id));
        Assert.Empty(settings.Current.Phones);
    }

    [Fact]
    public void Nobody_can_ask_without_a_code()
    {
        Assert.Null(pairing.Ask("", "Phone"));
        Assert.Null(pairing.Ask(null, null));
        pairing.Start();
        Assert.Null(pairing.Ask("", "Phone"));
        Assert.Null(pairing.Ask(pairing.Code!.Value, " \n "));
        Assert.Null(pairing.Ask(pairing.Code!.Value, new string('x', Pairing.LongestName + 1)));
        Assert.NotNull(pairing.Code); // Mistakes don't use it up.
    }

    [Fact]
    public void Turning_a_phone_away_leaves_it_out()
    {
        var key = AskWithCode();
        Assert.Equal(Standing.Waiting, pairing.StandingOf(key));
        pairing.Cancel();
        Assert.Equal(Standing.Unknown, pairing.StandingOf(key));
    }

    [Fact]
    public void Allowing_one_phone_never_lets_in_another()
    {
        AskWithCode("First");
        var first = pairing.Waiting!.Id;
        var key = AskWithCode("Second");
        Assert.False(pairing.Allow(first));
        Assert.Equal(Standing.Waiting, pairing.StandingOf(key));
    }

    [Fact]
    public void A_paired_phone_stays_paired_after_a_restart_until_removed()
    {
        var key = AskWithCode();
        Assert.True(pairing.Allow(pairing.Waiting!.Id));
        Assert.DoesNotContain(key, File.ReadAllText(Path.Combine(folder.Path, "settings.json")));

        var later = new Pairing(new SettingsStore(folder.Path), clock);
        Assert.Equal(Standing.Paired, later.StandingOf(key));
        later.Remove(settings.Current.Phones[0].Id);
        Assert.Equal(Standing.Unknown, later.StandingOf(key));
    }
}
