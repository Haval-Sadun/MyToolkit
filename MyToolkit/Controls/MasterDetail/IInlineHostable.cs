namespace MyToolkit.Controls;

/// <summary>A page that can also be shown inside a <see cref="MasterDetailView"/> detail pane; it hides the chrome the host replaces.</summary>
public interface IInlineHostable
{
    void OnHostedInline();
}
