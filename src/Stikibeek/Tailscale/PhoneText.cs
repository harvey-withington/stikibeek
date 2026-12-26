namespace Stikibeek;

/// <summary>Puts the state of phone access into words, for Settings and the tray menu.</summary>
static class PhoneText
{
    public static string Describe(PhoneAccess access) => access switch
    {
        { State: PhoneState.Working, Reachable: false } => Strings.Access_State_Unreachable,
        { State: PhoneState.Working, Reachable: true } => Strings.Access_State_Checked,
        { State: PhoneState.NotSetUp, HttpsPort: not 443 } => string.Format(Strings.Access_State_OtherPort, access.HttpsPort),
        _ => Strings.ResourceManager.GetString($"Access_State_{access.State}") ?? ""
    };

    /// <summary>True when the user has something to do before a phone can connect.</summary>
    public static bool NeedsAttention(PhoneAccess access) =>
        access.State is not (PhoneState.Working or PhoneState.Checking) || access.Funnel || access.Reachable == false;
}
