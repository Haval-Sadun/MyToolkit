using System.Net.Http.Json;
using System.Text.Json.Serialization;
using MyToolkit.Logging;

namespace MyToolkit.Services.Updates;

/// <summary>Asks a public GitHub repo for its latest release and decides whether it is newer than the running version and has an installer for this platform. Platform-free; the installing is <see cref="UpdateService"/>'s.</summary>
/// <param name="http">Owned by the caller.</param>
/// <param name="owner">The GitHub account or organisation.</param>
/// <param name="repo">The repository that publishes the releases (often a public mirror of a private source repo).</param>
/// <param name="userAgent">GitHub's API refuses a request without one.</param>
public sealed class GithubReleaseChecker(HttpClient http, string owner, string repo, string userAgent, AppLogger? logger = null)
{
    /// <summary>Null when up to date, the release has no asset ending in <paramref name="assetSuffix"/>, or a version cannot be read.</summary>
    /// <param name="currentVersion">The running version, such as "1.4.2".</param>
    /// <param name="assetSuffix">The installer's file extension on this platform, such as ".apk" or ".msi".</param>
    public async Task<AppUpdate?> CheckAsync(string currentVersion, string assetSuffix, CancellationToken cancellationToken = default)
    {
        // Per request, not on the shared client: that one is otherwise identical to every other the app builds.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{owner}/{repo}/releases/latest");
        request.Headers.UserAgent.ParseAdd(userAgent);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var release = await response.Content.ReadFromJsonAsync<GithubRelease>(cancellationToken).ConfigureAwait(false);
        if (release is null)
            return null;

        var update = Pick(release.TagName, release.HtmlUrl, (release.Assets ?? []).Select(a => (a.Name, a.BrowserDownloadUrl)), currentVersion, assetSuffix, out var latest, out var newer, out var assetName);
        if (update is not null && (release.Assets ?? []).FirstOrDefault(a => a.BrowserDownloadUrl == update.DownloadUrl)?.Digest is { } digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            update = update with { Sha256 = digest["sha256:".Length..] };

        if (latest is null)
            logger?.LogWarningEvent("update.version_unparsable", ("running", currentVersion), ("latest", release.TagName));
        else
            logger?.LogEvent("update.check", ("running", currentVersion), ("latest", latest), ("newer", newer), ("asset", assetName));

        return update;
    }

    /// <summary>The decision on its own, for tests: a leading "v" is ignored, and the first asset whose name ends in the suffix is the installer.</summary>
    public static AppUpdate? Pick(string tag, string releaseUrl, IEnumerable<(string Name, string Url)> assets, string currentVersion, string assetSuffix) => Pick(tag, releaseUrl, assets, currentVersion, assetSuffix, out _, out _, out _);

    private static AppUpdate? Pick(string tag, string releaseUrl, IEnumerable<(string Name, string Url)> assets, string currentVersion, string assetSuffix, out string? latest, out bool newer, out string? assetName)
    {
        latest = null;
        newer = false;
        assetName = null;
        var latestText = tag.TrimStart('v', 'V');
        if (!Version.TryParse(latestText, out var latestVersion) || !Version.TryParse(currentVersion, out var running))
            return null;

        // "1.4" and "1.4.0" are the same release; Version alone sorts the short one lower.
        latestVersion = Normalize(latestVersion);
        running = Normalize(running);

        latest = latestText;
        newer = latestVersion > running;
        var asset = assets.FirstOrDefault(a => a.Name.EndsWith(assetSuffix, StringComparison.OrdinalIgnoreCase));
        assetName = asset.Name;
        return newer && asset.Url is not null ? new AppUpdate(latestText, asset.Url, releaseUrl) : null;
    }

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    private sealed record GithubRelease([property: JsonPropertyName("tag_name")] string TagName, [property: JsonPropertyName("html_url")] string HtmlUrl, [property: JsonPropertyName("assets")] IReadOnlyList<GithubAsset>? Assets);

    private sealed record GithubAsset([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl, [property: JsonPropertyName("digest")] string? Digest = null);
}
