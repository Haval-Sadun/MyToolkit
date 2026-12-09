namespace MyToolkit.Controls;

/// <summary>A view in a <see cref="DetailHeader"/> footer that lays itself out differently inside a master-detail pane; the header tells it.</summary>
public interface IInlineAware
{
    bool IsInline { set; }
}
