namespace MyToolkit.Hosting;

/// <summary>Android Editor inside a scrolling sheet: it keeps its own touches (select, drag handles, scroll its text) and long-press always opens Cut/Copy/Paste.</summary>
internal static class EditorTouch
{
    internal static void Apply()
    {
#if ANDROID
        Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("OwnTouches", (handler, _) =>
        {
            var edit = handler.PlatformView;
            edit.Touch -= OnTouch;
            edit.Touch += OnTouch;
            edit.LongClick -= OnLongClick;
            edit.LongClick += OnLongClick;
            edit.ViewDetachedFromWindow -= OnDetached;
            edit.ViewDetachedFromWindow += OnDetached;
        });
#endif
    }

#if ANDROID
    private static float _downX;
    private static float _downY;
    private static Android.Views.ActionMode? _mode;
    private static int _heldStart = -1;
    private static int _heldEnd = -1;

    // The parent ScrollView must not steal the gesture while a finger is on the text.
    private static void OnTouch(object? sender, Android.Views.View.TouchEventArgs e)
    {
        e.Handled = false;
        if (sender is not Android.Views.View view || e.Event is not { } motion)
            return;

        var action = motion.ActionMasked;
        if (action == Android.Views.MotionEventActions.Down)
        {
            _downX = motion.GetX();
            _downY = motion.GetY();
            _heldStart = -1;
        }

        // Lifting the finger would place the cursor and drop the word we just selected.
        if (action is Android.Views.MotionEventActions.Up && _heldStart >= 0 && view is Android.Widget.EditText held)
        {
            var (start, end) = (_heldStart, _heldEnd);
            _heldStart = -1;
            held.Post(() => held.SetSelection(start, end));
        }

        var down = action is Android.Views.MotionEventActions.Down or Android.Views.MotionEventActions.Move or Android.Views.MotionEventActions.PointerDown;
        view.Parent?.RequestDisallowInterceptTouchEvent(down);
    }

    // Let Android's own selection run first; when it selected nothing (it declines inside some hosts) select the word and show our own bar.
    private static void OnLongClick(object? sender, Android.Views.View.LongClickEventArgs e)
    {
        e.Handled = false;
        if (sender is Android.Widget.EditText edit)
            edit.Post(() => EnsureSelectionBar(edit));
    }

    private static void EnsureSelectionBar(Android.Widget.EditText edit)
    {
        if (!edit.IsAttachedToWindow || edit.SelectionStart != edit.SelectionEnd || _mode is not null)
            return;

        var text = edit.Text ?? string.Empty;
        if (text.Length > 0 && edit.Layout is not null)
        {
            var at = Math.Clamp(edit.GetOffsetForPosition(_downX, _downY), 0, text.Length);
            var start = at;
            var end = at;
            while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
                start--;

            while (end < text.Length && char.IsLetterOrDigit(text[end]))
                end++;

            if (end == start)
                end = Math.Min(text.Length, start + 1);

            edit.SetSelection(start, end);
            (_heldStart, _heldEnd) = (start, end);
        }

        _mode = edit.StartActionMode(new SelectionBar(edit, (int)_downX, (int)_downY), Android.Views.ActionModeType.Floating);
    }

    private static void OnDetached(object? sender, Android.Views.View.ViewDetachedFromWindowEventArgs e)
    {
        _mode?.Finish();
        _mode = null;
    }

    private sealed class SelectionBar(Android.Widget.EditText edit, int x, int y) : Android.Views.ActionMode.Callback2
    {
        private const int Cut = Android.Resource.Id.Cut;
        private const int Copy = Android.Resource.Id.Copy;
        private const int Paste = Android.Resource.Id.Paste;
        private const int SelectAll = Android.Resource.Id.SelectAll;

        public override bool OnCreateActionMode(Android.Views.ActionMode? mode, Android.Views.IMenu? menu)
        {
            if (menu is null)
                return false;

            var hasText = (edit.Text?.Length ?? 0) > 0;
            var hasSelection = edit.SelectionStart != edit.SelectionEnd;
            if (hasSelection)
            {
                menu.Add(0, Cut, 0, Android.Resource.String.Cut);
                menu.Add(0, Copy, 1, Android.Resource.String.Copy);
            }

            menu.Add(0, Paste, 2, Android.Resource.String.Paste);
            if (hasText)
                menu.Add(0, SelectAll, 3, Android.Resource.String.SelectAll);

            return true;
        }

        public override bool OnPrepareActionMode(Android.Views.ActionMode? mode, Android.Views.IMenu? menu) => false;

        public override bool OnActionItemClicked(Android.Views.ActionMode? mode, Android.Views.IMenuItem? item)
        {
            if (item is null)
                return false;

            edit.OnTextContextMenuItem(item.ItemId);
            if (item.ItemId != SelectAll)
                mode?.Finish();

            return true;
        }

        public override void OnDestroyActionMode(Android.Views.ActionMode? mode) => _mode = null;

        public override void OnGetContentRect(Android.Views.ActionMode? mode, Android.Views.View? view, Android.Graphics.Rect? outRect) => outRect?.Set(x - 1, y - 1, x + 1, y + 1);
    }
#endif
}
