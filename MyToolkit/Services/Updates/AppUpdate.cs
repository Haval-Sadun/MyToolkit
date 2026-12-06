namespace MyToolkit.Services.Updates;

/// <summary>A newer release with an installer for this platform. <paramref name="Sha256"/> is the installer's hash as GitHub lists it (hex), when it does; the download is checked against it.</summary>
public sealed record AppUpdate(string Version, string DownloadUrl, string ReleaseUrl, string? Sha256 = null);
