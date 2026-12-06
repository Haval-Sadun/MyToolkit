namespace MyToolkit.Services.Updates;

/// <summary>A newer release with an installer for this platform.</summary>
public sealed record AppUpdate(string Version, string DownloadUrl, string ReleaseUrl);
