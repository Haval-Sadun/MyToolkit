namespace MyToolkit.Controls;

/// <summary>An image with rounded corners clipped natively, as one view: a Border around an Image costs two containers and a drawable per row, which adds up in a long list.</summary>
public class RoundedImage : Image
{
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(double), typeof(RoundedImage), 0d, propertyChanged: OnCornerRadiusChanged);

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    private static void OnCornerRadiusChanged(BindableObject bindable, object oldValue, object newValue) => ((RoundedImage)bindable).ApplyClip();

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        ApplyClip();
    }

    private void ApplyClip()
    {
#if ANDROID
        if (Handler?.PlatformView is not global::Android.Widget.ImageView view)
            return;

        var density = view.Resources?.DisplayMetrics?.Density ?? 1f;
        view.ClipToOutline = CornerRadius > 0;
        view.OutlineProvider = CornerRadius > 0 ? RoundOutline.For((float)CornerRadius * density) : null;
#elif WINDOWS
        Clip = CornerRadius > 0 ? new Microsoft.Maui.Controls.Shapes.RoundRectangleGeometry(new CornerRadius(CornerRadius), new Rect(0, 0, Width > 0 ? Width : WidthRequest, Height > 0 ? Height : HeightRequest)) : null;
#endif
    }

#if ANDROID
    // One provider per radius, shared by every image: a provider per view would be a Java peer each.
    private sealed class RoundOutline : global::Android.Views.ViewOutlineProvider
    {
        private static readonly Dictionary<float, RoundOutline> Cache = [];
        private readonly float _radius;

        private RoundOutline(float radius) => _radius = radius;

        public static RoundOutline For(float radius)
        {
            if (!Cache.TryGetValue(radius, out var provider))
                Cache[radius] = provider = new RoundOutline(radius);

            return provider;
        }

        public override void GetOutline(global::Android.Views.View? view, global::Android.Graphics.Outline? outline)
        {
            if (view is not null)
                outline?.SetRoundRect(0, 0, view.Width, view.Height, _radius);
        }
    }
#endif
}
