using System.Diagnostics;
using System.Text.RegularExpressions;
using Octokit;

namespace WatchedFilmsTracker.Source.BackgroundServices;

internal static class CheckForUpdateService
{
    public enum UpdateStatusCheck
    {
        NoUpdate,
        UpdateAvailable,
        ErrorChecking
    }

    private static readonly Regex VersionPattern = new(
        @"\A[vV]?(?<version>[0-9]+\.[0-9]+(?:\.[0-9]+){0,2})(?:-(?<prerelease>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static Version NewVersion { get; private set; } = new(0, 0);

    public static string NewReleaseUrl { get; private set; } = string.Empty;

    public static UpdateStatusCheck UpdateStatus { get; private set; }

    public static async Task<UpdateStatusCheck> IsNewerVersionOnGitHubAsync()
    {
        var client = new GitHubClient(new ProductHeaderValue("WatchedFilmsWPF"));
        NewReleaseUrl = string.Empty;
        try
        {
            // GetLatest deliberately checks stable releases only.
            var releaseOnGitHub = await client.Repository.Release.GetLatest("OskarKamil", "WatchedFilmsWPF");
            Debug.WriteLine($"Latest GitHub release: {releaseOnGitHub.TagName} - {releaseOnGitHub.Name}");

            UpdateStatus = GetUpdateStatus(ProgramInformation.Version, releaseOnGitHub.TagName);
            if (UpdateStatus == UpdateStatusCheck.UpdateAvailable)
            {
                TryParseVersion(releaseOnGitHub.TagName, out var releaseVersion, out _);
                NewVersion = releaseVersion;
                NewReleaseUrl = releaseOnGitHub.HtmlUrl;
            }

            return UpdateStatus;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"An error occurred while checking for the latest release: {ex.Message}");
            return UpdateStatus = UpdateStatusCheck.ErrorChecking;
        }
    }

    /// <summary>Compares the current build with a stable release, including historic two-part tags.</summary>
    internal static UpdateStatusCheck GetUpdateStatus(string? currentVersion, string? stableReleaseTag)
    {
        if (!TryParseVersion(currentVersion, out var current, out bool currentIsPrerelease) ||
            !TryParseVersion(stableReleaseTag, out var release, out bool releaseIsPrerelease) ||
            releaseIsPrerelease)
            return UpdateStatusCheck.ErrorChecking;

        int comparison = NormalizeVersion(release).CompareTo(NormalizeVersion(current));
        return comparison > 0 || (comparison == 0 && currentIsPrerelease)
            ? UpdateStatusCheck.UpdateAvailable
            : UpdateStatusCheck.NoUpdate;
    }

    private static bool TryParseVersion(string? value, out Version version, out bool isPrerelease)
    {
        version = new Version(0, 0);
        isPrerelease = false;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        Match match = VersionPattern.Match(value);
        if (!match.Success || !Version.TryParse(match.Groups["version"].Value, out var parsed))
            return false;

        version = parsed;
        isPrerelease = match.Groups["prerelease"].Success;
        return true;
    }

    private static Version NormalizeVersion(Version version)
    {
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }
}