using Microsoft.Data.Sqlite;

namespace MyToolkit.Services;

/// <summary>Closes idle SQLite connections when <see cref="BackgroundMemoryRelease"/> runs; they reopen on demand. Registered by UseMyToolkit, a no-op in an app without SQLite.</summary>
internal sealed class SqlitePoolRelease : IMemoryReleasable
{
    public void Release() => SqliteConnection.ClearAllPools();
}
