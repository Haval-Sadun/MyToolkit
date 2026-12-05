namespace MyToolkit.Storage;

/// <summary>Where a small state is kept as one text; the app's implementation is its preferences, tests use memory.</summary>
public interface ITextStorage
{
    string? Load();

    void Save(string text);
}
