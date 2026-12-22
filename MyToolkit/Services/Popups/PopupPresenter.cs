using System.Collections;

using MyToolkit.Logging;
using MyToolkit.Theme;
using UXDivers.Popups;
using UXDivers.Popups.Maui;
using UXDivers.Popups.Maui.Controls;
using UXDivers.Popups.Services;

namespace MyToolkit.Services.Popups;

/// <summary>
/// Default <see cref="IPopupPresenter"/> implementation. Each method constructs the relevant
/// UXDivers popup, wires its buttons to a <see cref="TaskCompletionSource{TResult}"/> and shows it
/// through <see cref="IPopupService.Current"/>. Stateless — registered as a singleton.
/// </summary>
public sealed class PopupPresenter : IPopupPresenter
{
    private static IPopupService Service => IPopupService.Current;
    private static readonly List<PopupPage> Open = [];

    /// <summary>True while a popup that waits for a result is on screen; the platform back handler uses it to close the popup before the page under it.</summary>
    internal static bool AnyOpen => Open.Count > 0;

    /// <summary>Raised on the UI thread when <see cref="AnyOpen"/> changes.</summary>
    internal static event Action? OpenChanged;

    /// <summary>Closes the topmost open popup (as a dismiss); false when none is open. A page in a modal window calls it first from OnBackButtonPressed, since the activity-level back handler never sees that press.</summary>
    public static bool TryCloseTop()
    {
        if (Open.Count == 0)
            return false;

        _ = PopQuietlyAsync(Open[^1]);
        return true;
    }

    // ── Transient notifications ─────────────────────────────────────────────

    public Task ToastAsync(string title, string? icon = null, Color? iconColor = null,
        VerticalPosition position = VerticalPosition.Bottom)
    {
        var popup = new Toast { Title = title, VerticalPosition = position };
        if (icon is not null) popup.IconText = icon;
        if (iconColor is not null) popup.IconColor = iconColor;
        ApplySafeArea(popup);
        return Service.PushAsync(popup);
    }

    public Task FloaterAsync(string title, string text, string? icon = null, Color? iconColor = null,
        VerticalPosition position = VerticalPosition.Top)
    {
        var popup = new FloaterPopup { Title = title, Text = text, VerticalPosition = position };
        if (icon is not null) popup.IconText = icon;
        if (iconColor is not null) popup.IconColor = iconColor;
        ApplySafeArea(popup);
        return Service.PushAsync(popup);
    }

    // ── Informational (single dismiss) ──────────────────────────────────────

    public Task AlertAsync(string text, string? title = null, string? closeIcon = null, Color? closeIconColor = null, string? actionText = null, bool startAligned = false)
        => ShowAlertAsync(PopupKit.DefaultInfoIcon(), title, text, actionText, startAligned ? TextAlignment.Start : TextAlignment.Center);

    public Task IconAlertAsync(string icon, string title, string text, string? actionText = null, Color? iconColor = null)
        => ShowAlertAsync(icon, title, text, actionText);

    private static Task ShowAlertAsync(string? icon, string? title, string text, string? actionText, TextAlignment alignment = TextAlignment.Center)
    {
        var tcs = new TaskCompletionSource<bool>();
        DialogPopup? popup = null;
        popup = new DialogPopup(icon, title, text, actionText ?? "OK", PopupKit.ButtonKind.Primary, () => Resolve(popup!, tcs, true), messageAlignment: alignment);
        ApplySafeArea(popup);
        return ShowForResultAsync(popup, tcs, dismissed: true);
    }

    // ── Decisions ───────────────────────────────────────────────────────────

    public Task<bool> ConfirmAsync(string title, string text, string acceptText, string? cancelText = null, bool isDestructive = false)
    {
        var tcs = new TaskCompletionSource<bool>();
        DialogPopup? popup = null;
        popup = new DialogPopup(null, title, text, acceptText, isDestructive ? PopupKit.ButtonKind.Danger : PopupKit.ButtonKind.Primary, () => Resolve(popup!, tcs, true), cancelText, () => Resolve(popup!, tcs, false));
        ApplySafeArea(popup);
        return ShowForResultAsync(popup, tcs, dismissed: false);
    }

    public Task<bool> ActionModalAsync(string title, View content, string actionText, string? closeIcon = null, string cancelText = "Cancel")
    {
        var tcs = new TaskCompletionSource<bool>();
        SheetPopup? popup = null;
        var footer = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PopupKit.PillButton(actionText, PopupKit.ButtonKind.Primary, () => Resolve(popup!, tcs, true)),
                PopupKit.PillButton(cancelText, PopupKit.ButtonKind.Ghost, () => Resolve(popup!, tcs, false)),
            },
        };
        popup = new SheetPopup(title, content, footer, scrollBody: content is not (ScrollView or ItemsView));
        return ShowForResultAsync(popup, tcs, dismissed: false);
    }

    // ── Collection input ────────────────────────────────────────────────────

    public Task<IReadOnlyList<string>?> FormAsync(string title, string actionText, IEnumerable<FormField> fields, string? text = null)
    {
        var tcs = new TaskCompletionSource<IReadOnlyList<string>?>();
        var list = fields.ToList();
        SheetPopup? popup = null;
        void Submit() => Resolve<IReadOnlyList<string>?>(popup!, tcs, list.Select(field => field.Value ?? string.Empty).ToList());

        var body = new VerticalStackLayout { Spacing = 12 };
        if (text is not null)
            body.Add(PopupKit.Text(text, 15, false, "TextSecondaryColor", TextAlignment.Start));

        Entry? first = null;
        for (var i = 0; i < list.Count; i++)
        {
            body.Add(PopupKit.FormEntry(list[i], i == list.Count - 1, Submit, out var input));
            first ??= input;
        }

        var footer = PopupKit.PillButton(actionText, PopupKit.ButtonKind.Primary, Submit);
        popup = new SheetPopup(title, body, footer, scrollBody: true, avoidKeyboard: true, focusTarget: first);
        return ShowForResultAsync<IReadOnlyList<string>?>(popup, tcs, dismissed: null);
    }

    public Task<bool> ListActionAsync(string title, IEnumerable items, DataTemplate itemTemplate, string? actionText = null)
    {
        var tcs = new TaskCompletionSource<bool>();
        SheetPopup? popup = null;
        var list = new VerticalStackLayout { Spacing = 4 };
        BindableLayout.SetItemsSource(list, items);
        BindableLayout.SetItemTemplate(list, itemTemplate);
        var footer = actionText is null ? null : PopupKit.PillButton(actionText, PopupKit.ButtonKind.Primary, () => Resolve(popup!, tcs, true));
        popup = new SheetPopup(title, list, footer, scrollBody: true);
        return ShowForResultAsync(popup, tcs, dismissed: false);
    }

    public Task<T?> OptionSheetAsync<T>(string title, IEnumerable<PopupOption<T>> options, string? closeIcon = null)
    {
        var tcs = new TaskCompletionSource<T?>();
        SheetPopup? popup = null;
        var body = new VerticalStackLayout { Spacing = 4 };
        string? group = null;
        var list = options.ToList();
        var reserveIconSlot = list.Any(option => PopupKit.HasLeadingIcon(option.Icon));
        foreach (var option in list)
        {
            if (option.GroupName is not null && option.GroupName != group)
                body.Add(PopupKit.GroupHeader(option.GroupName));

            group = option.GroupName;
            var value = option.Value;
            body.Add(PopupKit.OptionRow(option.Text, option.Icon, option.IconColor, option.IsDestructive, reserveIconSlot, () => Resolve<T?>(popup!, tcs, value)));
        }

        popup = new SheetPopup(title, body, scrollBody: true);
        return ShowForResultAsync<T?>(popup, tcs, dismissed: default);
    }

    public Task<T?> CustomSheetAsync<T>(string? title, Func<Action<T?>, View> buildContent)
    {
        var tcs = new TaskCompletionSource<T?>();
        SheetPopup? popup = null;
        var content = buildContent(result => Resolve<T?>(popup!, tcs, result));
        popup = new SheetPopup(title, content, (content as ISheetFooterProvider)?.Footer, scrollBody: content is not (ScrollView or ItemsView), manualKeyboard: true);
        return ShowForResultAsync<T?>(popup, tcs, dismissed: default);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Pads the popup by the system safe-area insets on every edge so its content (especially
    /// bottom-anchored sheets) clears the Android gesture / 3-button navigation bar under the
    /// enforced edge-to-edge layout of Android 15+.
    /// </summary>
    private static void ApplySafeArea(PopupPage popup)
    {
#if ANDROID
        // SafeAreaAsPadding.All reads insets forwarded through the MAUI page layer. Pages
        // that deliberately opt out of safe-area handling (e.g. full-screen image viewers)
        // zero those forwarded insets, leaving bottom-anchored popups behind the nav bar.
        // Reading RootWindowInsets from the DecorView is reliable regardless of what the
        // current page does with insets.
        var insets = PopupKit.SystemBarsInsetsDp();
        if (insets != default)
        {
            popup.Padding = new Thickness(insets.Left, insets.Top, insets.Right, insets.Bottom);
            return;
        }
#endif
        popup.SafeAreaAsPadding = SafeAreaAsPadding.All;
    }

    /// <summary>Completes <paramref name="tcs"/> once and closes <paramref name="popup"/>.</summary>
    private static void Resolve<T>(PopupPage popup, TaskCompletionSource<T> tcs, T value)
    {
        // A second press must not pop again: UXDivers throws for a popup that is already gone, and nobody observes it.
        if (!tcs.TrySetResult(value))
            return;

        _ = PopQuietlyAsync(popup);
    }

    private static async Task PopQuietlyAsync(PopupPage popup)
    {
        try
        {
            await Service.PopAsync(popup);
        }
        catch (InvalidOperationException)
        {
            // Already closed by a background tap or a drag.
        }
    }

    /// <summary>Lets go of a closed popup: UXDivers leaves it attached to the Window, whose event lists then keep every popup ever opened (25 of 25 in an Android heap dump). Android only: a Windows dump after five sheets held none.</summary>
    private static void Release(PopupPage popup)
    {
#if ANDROID
        // After the closing animation.
        popup.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(600), () =>
        {
            DisconnectViews(popup);
            try
            {
                popup.Parent?.RemoveLogicalChild(popup);
                popup.Parent = null;
            }
            catch (Exception ex)
            {
                SilentFailure.Log(ex, "popup.detach_failed", ("kind", popup.GetType().Name));
            }

            ServiceHelper.GetSafe<AppLogger>()?.LogEvent("popup.released", ("kind", popup.GetType().Name));
        });
#endif
    }

#if ANDROID
    private static void DisconnectViews(PopupPage popup)
    {
        // One by one: the popup's own native view is already disposed, and its error must not keep the content connected.
        foreach (var view in popup.GetVisualTreeDescendants().OfType<View>().ToList())
        {
            if (HandlerProperties.GetDisconnectPolicy(view) == HandlerDisconnectPolicy.Manual)
                continue;

            try
            {
                view.Handler?.DisconnectHandler();
            }
            catch (ObjectDisposedException)
            {
                // Android freed it first.
            }
            catch (Exception ex)
            {
                SilentFailure.Log(ex, "popup.disconnect_failed", ("view", view.GetType().Name));
            }
        }
    }
#endif

    /// <summary>
    /// Shows <paramref name="popup"/> and awaits its result. If the popup is dismissed without a
    /// button resolving the result (e.g. background tap), <paramref name="dismissed"/> is returned.
    /// </summary>
    private static async Task<T> ShowForResultAsync<T>(PopupPage popup, TaskCompletionSource<T> tcs, T dismissed)
    {
        void OnPopped(object? sender, PopupEventArgs e)
        {
            if (!ReferenceEquals(e.PopupPage, popup)) return;
            Service.PopupPopped -= OnPopped;
            tcs.TrySetResult(dismissed);
        }

        // Its own handler: a button resolves the result before the popup is gone.
        void OnGone(object? sender, PopupEventArgs e)
        {
            if (!ReferenceEquals(e.PopupPage, popup))
                return;

            Service.PopupPopped -= OnGone;
            Release(popup);
        }

        Service.PopupPopped += OnPopped;
        Service.PopupPopped += OnGone;
        Open.Add(popup);
        OpenChanged?.Invoke();
        try
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            PopupTheme.Refresh();
            var themeMs = timer.ElapsedMilliseconds;
            // A popup is a page of its own, outside the shell the chosen language laid out right to left (or left to right): without this its start-aligned text and button order ignore the app's direction.
            popup.FlowDirection = Direction.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            await Service.PushAsync(popup);
            ServiceHelper.GetSafe<AppLogger>()?.LogEvent("popup.open", ("kind", popup.GetType().Name), ("theme_ms", themeMs), ("push_ms", timer.ElapsedMilliseconds - themeMs));
            return await tcs.Task;
        }
        catch
        {
            // Never shown: it will not be popped either.
            Service.PopupPopped -= OnGone;
            throw;
        }
        finally
        {
            Service.PopupPopped -= OnPopped;
            Open.Remove(popup);
            OpenChanged?.Invoke();
        }
    }
}
