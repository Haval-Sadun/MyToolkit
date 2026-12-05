namespace MyToolkit.Hosting;

/// <summary>Switches off the native frame of an Entry: apps put their own rounded pill around search fields, so the native underline or border is a stray second one.</summary>
internal static class EntryChrome
{
    internal static void Apply()
    {
#if ANDROID
        // Android's EditText draws its own underline.
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoUnderline", (handler, _) => handler.PlatformView.Background = null);
#elif IOS
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoInnerBorder", (handler, _) =>
        {
            handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
            handler.PlatformView.BackgroundColor = UIKit.UIColor.Clear;
        });
#elif WINDOWS
        // WinUI's TextBox draws its own fill and bottom border (thicker and accent coloured while focused): switched off in every state.
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoInnerBorder", (handler, _) =>
        {
            var clear = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var none = new Microsoft.UI.Xaml.Thickness(0);
            var box = handler.PlatformView;
            box.BorderThickness = none;
            box.Background = clear;
            foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused", "TextControlBackgroundDisabled", "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused", "TextControlBorderBrushDisabled" })
                box.Resources[key] = clear;

            box.Resources["TextControlBorderThemeThickness"] = none;
            box.Resources["TextControlBorderThemeThicknessFocused"] = none;
        });
#endif
    }
}
