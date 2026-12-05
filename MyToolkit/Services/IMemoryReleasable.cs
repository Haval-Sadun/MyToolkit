namespace MyToolkit.Services;

/// <summary>A service or cache that can drop what it rebuilds on demand. Every one registered as <see cref="IMemoryReleasable"/> is released once the app has sat in the background or the OS asks for memory.</summary>
public interface IMemoryReleasable
{
    /// <summary>Runs on the UI thread; must not throw.</summary>
    void Release();
}
