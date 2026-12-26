using System.IO;
using System.Text.RegularExpressions;
using Octokit;

namespace WatchedFilmsTracker.Source.BackgroundServices;

internal enum UpdateChannel
{
    Stable,
    Beta,
    Preview
}

internal sealed record AvailableUpdate(UpdateChannel Channel, string Version, int? BetaNumber, Uri? Page)
{
    public string DisplayName => BetaNumber.HasValue ? $"{Version} Beta {BetaNumber}" : $"{Version} {Channel}";
}

internal static class CheckForUpdateService
{
    // Keep historic two- and four-part versions and compact beta tags such as 0.16beta2.
    private static readonly Regex VersionPattern = new(
        @"\Av?(?<number>[0-9]+\.[0-9]+(?:\.[0-9]+){0,2})" +
        @"(?:-?(?<beta>beta(?:[.-]?(?<iteration>[0-9]+))?)|-(?<other>[0-9a-z-]+(?:\.[0-9a-z-]+)*))?" +
        @"(?:\+[0-9a-z-]+(?:\.[0-9a-z-]+)*)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static async Task<IReadOnlyList<AvailableUpdate>> CheckAsync()
    {
        var client = new GitHubClient(new ProductHeaderValue("WatchedFilmsWPF"));
        client.SetRequestTimeout(TimeSpan.FromSeconds(15));
        var releases = await client.Repository.Release.GetAll("OskarKamil", "WatchedFilmsWPF");
        return SelectUpdates(ProgramInformation.Version, releases);
    }

    internal static IReadOnlyList<AvailableUpdate> SelectUpdates(string currentVersion, IEnumerable<Release> releases)
    {
        var current = ParseVersion(currentVersion) ?? throw new InvalidDataException("Invalid installed version.");
        var candidates = new List<(ReleaseVersion Version, Uri? Page)>();
        bool hasPublishedReleases = false;
        foreach (var release in releases)
        {
            if (release.Draft)
                continue;

            hasPublishedReleases = true;
            if (ParseVersion(release.TagName, release.Prerelease) is not { } version ||
                !Uri.TryCreate(release.HtmlUrl, UriKind.Absolute, out var page) ||
                page.Scheme != Uri.UriSchemeHttps || page.Host != "github.com")
                continue;

            candidates.Add((version, page));
        }

        if (hasPublishedReleases && candidates.Count == 0)
            throw new InvalidDataException("No GitHub release could be read.");

        return ChooseUpdates(current, candidates);
    }

#if DEBUG
    internal static IReadOnlyList<AvailableUpdate> Simulate(string currentVersion, bool stable, bool beta)
    {
        var current = ParseVersion(currentVersion) ?? throw new InvalidDataException("Invalid installed version.");
        var candidates = new List<(ReleaseVersion Version, Uri? Page)>();
        int nextMinor = current.Number.Minor + 1;
        if (stable)
            candidates.Add((ParseVersion($"{current.Number.Major}.{nextMinor}")!, null));

        if (beta)
        {
            // With both choices, advance another minor so the stable release doesn't supersede the beta.
            string tag = !stable && current.Stage == Stage.Beta
                ? $"{current.NumberText}-beta.{(current.Iteration ?? 0) + 1}"
                : $"{current.Number.Major}.{(stable ? nextMinor + 1 : nextMinor)}-beta.1";
            candidates.Add((ParseVersion(tag)!, null));
        }

        return ChooseUpdates(current, candidates);
    }
#endif

    private static IReadOnlyList<AvailableUpdate> ChooseUpdates(ReleaseVersion current,
        List<(ReleaseVersion Version, Uri? Page)> candidates)
    {
        // A beta stops being useful once the same version (or a newer one) is stable.
        var updates = new List<AvailableUpdate>(2);
        var baseline = current.Key;
        foreach (var stage in new[] { Stage.Stable, Stage.Beta })
        {
            var (version, page) = candidates.Where(item => item.Version.Stage == stage)
                .OrderByDescending(item => item.Version.Key).FirstOrDefault();
            if (version == null || version.Key.CompareTo(baseline) <= 0)
                continue;

            updates.Add(new AvailableUpdate(version.Channel, version.NumberText, version.Iteration, page));
            baseline = version.Key;
        }

        return updates;
    }

    // Storage migrations apply to the whole release line, including its development builds.
    internal static Version? GetVersionNumber(string tag)
    {
        return ParseVersion(tag)?.Number;
    }

    private static ReleaseVersion? ParseVersion(string? tag, bool prerelease = false)
    {
        Match match = VersionPattern.Match(tag ?? string.Empty);
        string numberText = match.Groups["number"].Value;
        if (!match.Success || !Version.TryParse(numberText, out var number))
            return null;

        number = new Version(number.Major, number.Minor, Math.Max(0, number.Build), Math.Max(0, number.Revision));
        if (match.Groups["beta"].Success)
        {
            int? iteration = null;
            if (match.Groups["iteration"].Success)
            {
                if (!int.TryParse(match.Groups["iteration"].Value, out int parsed))
                    return null;
                iteration = parsed;
            }

            return new ReleaseVersion(numberText, number, Stage.Beta, iteration, UpdateChannel.Beta);
        }

        if (match.Groups["other"].Success)
        {
            string label = match.Groups["other"].Value.Split('.')[0].ToLowerInvariant();
            var stage = label is "dev" or "snapshot" or "alpha" ? Stage.Development : Stage.OtherPrerelease;
            return new ReleaseVersion(numberText, number, stage, null, UpdateChannel.Preview);
        }

        // GitHub can mark a numeric tag as a prerelease without identifying it as a beta.
        return prerelease
            ? new ReleaseVersion(numberText, number, Stage.Beta, null, UpdateChannel.Preview)
            : new ReleaseVersion(numberText, number, Stage.Stable, null, UpdateChannel.Stable);
    }

    // Compare installed development builds too, but only offer stable and public beta/preview releases.
    private enum Stage
    {
        Development,
        Beta,
        OtherPrerelease,
        Stable
    }

    private sealed record ReleaseVersion(
        string NumberText,
        Version Number,
        Stage Stage,
        int? Iteration,
        UpdateChannel Channel)
    {
        public (Version, Stage, int?) Key => (Number, Stage, Iteration);
    }
}