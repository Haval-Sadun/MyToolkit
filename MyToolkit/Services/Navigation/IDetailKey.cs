namespace MyToolkit.Services.Navigation;

/// <summary>Implemented by a detail page's view-model: pushing a page with the same key as the one on top is skipped.</summary>
public interface IDetailKey
{
    /// <summary>What this page shows (an id); null while unknown.</summary>
    string? DetailKey { get; }
}
