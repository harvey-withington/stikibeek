using Stikibeek.Helper;

namespace Stikibeek;

/// <summary>Puts the update news into words.</summary>
static class UpdateText
{
    public static string Describe(UpdateNews news, bool installed)
    {
        var parts = new List<string> { string.Format(Strings.Update_Current, news.Current) };
        var last = news.Last;
        if (last.Step == UpdateStep.WentBack && last.Version > news.Current) parts.Add(string.Format(Strings.Update_WentBack, last.Version));
        else if (last.Step == UpdateStep.Failed && last.Version > news.Current) parts.Add(string.Format(Strings.Update_Failed, last.Version));

        if (news.Newer is { } newer) parts.Add(string.Format(Strings.Update_Available, newer.Version));
        else if (news.CheckFailed) parts.Add(Strings.Update_CheckFailed);
        if (!installed) parts.Add(Strings.Update_NotInstalled);
        return string.Join(" ", parts);
    }
}