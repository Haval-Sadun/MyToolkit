namespace MyToolkit.Backup;

/// <summary>A web link to a backup file kept somewhere else (a cloud folder, a server): what is accepted, and the rewrite that turns a "share" page into the file itself. Platform-free.</summary>
public static class BackupLink
{
    /// <summary>The largest file taken from a link: a backup is a database and a few settings.</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    /// <summary>False for anything that is not an https address; the address to fetch otherwise. Plain http is refused: a backup holds the listening history.</summary>
    public static bool TryNormalize(string? text, out Uri address)
    {
        address = new Uri("about:blank");
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host))
            return false;

        address = Direct(uri);
        return true;
    }

    // A Drive or Dropbox "share" link opens a web page; these forms download the file.
    private static Uri Direct(Uri uri)
    {
        if (uri.Host.Equals("drive.google.com", StringComparison.OrdinalIgnoreCase))
        {
            var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var index = Array.IndexOf(parts, "d");
            var id = index >= 0 && index + 1 < parts.Length ? parts[index + 1] : QueryValue(uri, "id");
            if (!string.IsNullOrEmpty(id))
                return new Uri($"https://drive.google.com/uc?export=download&id={Uri.EscapeDataString(id)}");
        }

        if (uri.Host.Equals("www.dropbox.com", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("dropbox.com", StringComparison.OrdinalIgnoreCase))
        {
            var kept = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Where(pair => !pair.StartsWith("dl=", StringComparison.Ordinal)).Append("dl=1");
            return new UriBuilder(uri) { Query = string.Join('&', kept) }.Uri;
        }

        return uri;
    }

    private static string? QueryValue(Uri uri, string key)
    {
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = pair.Split('=', 2);
            if (split.Length == 2 && split[0] == key)
                return Uri.UnescapeDataString(split[1]);
        }

        return null;
    }
}
