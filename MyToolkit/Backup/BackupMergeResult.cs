namespace MyToolkit.Backup;

/// <summary>One kind of thing a merge added. <paramref name="Glyph"/> is the icon glyph, <paramref name="LabelKey"/> the app's resource key for its name.</summary>
public sealed record BackupMergeRow(string Glyph, string LabelKey, int Count);

/// <summary>What adding a backup to the current data brought in, as rows the report sheet shows. Platform-free.</summary>
public sealed record BackupMergeResult(IReadOnlyList<BackupMergeRow> Rows)
{
    public int Total => Rows.Sum(row => row.Count);
}
