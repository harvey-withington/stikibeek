using System.Security.Cryptography;
using System.Text;

namespace Stikibeek;

enum Standing { Unknown, Waiting, Paired }

/// <summary>A code that lets one phone ask to be paired.</summary>
sealed record PairingCode(string Value, DateTimeOffset Expires);

/// <summary>
/// Decides which phones may see anything. A phone needs a code from the PC, and then the user's approval on the PC.
/// It proves itself with a random key, of which the PC keeps only a hash.
/// </summary>
sealed class Pairing(SettingsStore settings, TimeProvider clock)
{
    public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5);
    public const int LongestName = 40;
    const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // None that look alike.
    const int CodeLength = 8, KeyBytes = 32;

    readonly Lock gate = new();
    PairingCode? code;
    PairedPhone? waiting;
    DateTimeOffset waitingExpires;

    /// <summary>May come from any thread.</summary>
    public event Action? Changed;

    public PairingCode? Code { get { lock (gate) return code?.Expires > clock.GetUtcNow() ? code : null; } }

    /// <summary>The phone that used the code and now needs the user's answer, or null.</summary>
    public PairedPhone? Waiting { get { lock (gate) return waitingExpires > clock.GetUtcNow() ? waiting : null; } }

    /// <summary>Makes a new code. Any earlier code or waiting phone no longer counts.</summary>
    public void Start()
    {
        lock (gate)
        {
            waiting = null;
            code = new(RandomNumberGenerator.GetString(CodeLetters, CodeLength), clock.GetUtcNow() + CodeLife);
        }
        Changed?.Invoke();
    }

    public void Cancel()
    {
        lock (gate)
        {
            code = null;
            waiting = null;
        }
        Changed?.Invoke();
    }

    /// <summary>Uses up the code. Returns the phone's key, which works only once the user allows it, or null.</summary>
    public string? Ask(string? offered, string? name)
    {
        var typed = new string([.. (offered ?? "").Where(char.IsLetterOrDigit)]).ToUpperInvariant();
        var shown = new string([.. (name ?? "").Where(c => !char.IsControl(c))]).Trim();
        if (shown.Length is 0 or > LongestName) return null;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(KeyBytes));
        lock (gate)
        {
            if (Code is not { } current || !Same(current.Value, typed)) return null;
            code = null;
            waiting = new(Guid.NewGuid(), shown, HashOf(key), clock.GetUtcNow());
            waitingExpires = clock.GetUtcNow() + CodeLife;
        }
        Changed?.Invoke();
        return key;
    }

    /// <summary>Returns false if that phone is no longer the one waiting.</summary>
    /// <exception cref="IOException">The settings couldn't be saved. The phone keeps waiting.</exception>
    public bool Allow(Guid id)
    {
        lock (gate)
        {
            if (Waiting is not { } phone || phone.Id != id) return false;
            settings.Update(s => s with { Phones = [.. s.Phones, phone] });
            waiting = null;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Shuts the phone out at once.</summary>
    public void Remove(Guid id)
    {
        settings.Update(s => s with { Phones = [.. s.Phones.Where(p => p.Id != id)] });
        Changed?.Invoke();
    }

    public Standing StandingOf(string? key)
    {
        if (string.IsNullOrEmpty(key)) return Standing.Unknown;
        var hash = HashOf(key);
        if (settings.Current.Phones.Any(p => Same(p.KeyHash, hash))) return Standing.Paired;
        return Waiting is { } phone && Same(phone.KeyHash, hash) ? Standing.Waiting : Standing.Unknown;
    }

    public static string HashOf(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    static bool Same(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
