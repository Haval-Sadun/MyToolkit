namespace MyToolkit.Platforms.Windows;

/// <summary>The window's title bar drawn by the app instead of the system: the page colour runs to the top edge and the minimise, maximise and close buttons sit on it, so no grey system strip is left. Follows light and dark.</summary>
public static class AppTitleBar
{
    /// <param name="title">Text shown on the bar.</param>
    /// <param name="background">Colour token behind the bar, without the Light/Dark ending.</param>
    /// <param name="foreground">Colour token for the title and the buttons.</param>
    public static TitleBar Create(string title, string background, string foreground)
    {
        var bar = new TitleBar { Title = title };
        bar.SetAppThemeColor(VisualElement.BackgroundColorProperty, Token(background, "Light"), Token(background, "Dark"));
        bar.SetAppThemeColor(TitleBar.ForegroundColorProperty, Token(foreground, "Light"), Token(foreground, "Dark"));
        return bar;
    }

    private static Color Token(string name, string theme) => Application.Current?.Resources.TryGetValue(name + theme, out var value) == true && value is Color color ? color : Colors.Gray;
}
