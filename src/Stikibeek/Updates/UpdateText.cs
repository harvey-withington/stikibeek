using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>Puts the update news into words.</summary>
static class UpdateText
{
    /// <summary>Everything before 1.0 is a beta, and says so.</summary>
    public static string Name(Version version) => version.Major == 0 ? string.Format(Strings.Update_Beta, version) : version.ToString();

    public static string Describe(UpdateNews news, bool installed)
    {
        if (news.Running) return news.Last.Step switch
        {
            UpdateStep.Downloading => string.Format(Strings.Update_Downloading, news.Last.Version),
            UpdateStep.Installing => string.Format(Strings.Update_Installing, news.Last.Version),
            _ => Strings.Update_Starting
        };
        var parts = new List<string> { string.Format(Strings.Update_Current, Name(news.Current)) };
        if (news.Newer is { } newer) parts.Add(string.Format(Strings.Update_Available, newer.Version));
        else if (news.CheckFailed) parts.Add(Strings.Update_CheckFailed);
        if (!installed) parts.Add(Strings.Update_NotInstalled);
        return string.Join(" ", parts);
    }

    /// <summary>What went wrong with the latest update, or nothing.</summary>
    public static string Problem(UpdateNews news) => news.Running ? ""
        : news.NotStarted ? Strings.Update_CantStart
        : news.Last.Version is not { } version || version <= news.Current ? ""
        : news.Last.Step == UpdateStep.WentBack ? string.Format(Strings.Update_WentBack, version)
        : news.Last.Step == UpdateStep.Failed ? string.Format(Strings.Update_Failed, version) : "";
}
