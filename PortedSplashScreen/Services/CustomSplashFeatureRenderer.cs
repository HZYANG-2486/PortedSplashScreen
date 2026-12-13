using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 把通用特性应用到组件控件上。特性按固定顺序包装，顺序与样式文件中的数组顺序无关，
/// 保证同一份样式在任何版本中渲染一致。
/// </summary>
internal static class CustomSplashFeatureRenderer
{
    /// <summary>依次应用圆角、描边、阴影与蒙版。透明度与旋转由调用方设置在最外层。</summary>
    public static Control Apply(Control control, CustomSplashElement element,
        CustomSplashRenderContext context)
    {
        var corner = Math.Clamp(CustomSplashFeatureRegistry.GetCornerRadius(element), 0, 1000);

        if (corner > 0.01)
        {
            control = new Border
            {
                CornerRadius = new CornerRadius(corner),
                ClipToBounds = true,
                Child = control
            };
        }

        if (CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Outline) is { } outline &&
            outline.Thickness > 0.01)
        {
            control = new Border
            {
                BorderBrush = new SolidColorBrush(ParseColor(outline.Color, Colors.Transparent)),
                BorderThickness = new Thickness(Math.Clamp(outline.Thickness, 0, 50)),
                CornerRadius = new CornerRadius(corner),
                Background = Brushes.Transparent,
                Child = control
            };
        }

        if (CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Shadow) is { } shadow)
        {
            control = new Border
            {
                CornerRadius = new CornerRadius(corner),
                Background = Brushes.Transparent,
                BoxShadow = new BoxShadows(new BoxShadow
                {
                    Color = ParseColor(shadow.Color, Color.FromArgb(128, 0, 0, 0)),
                    Blur = Math.Clamp(shadow.Blur, 0, 200),
                    OffsetX = Math.Clamp(shadow.OffsetX, -200, 200),
                    OffsetY = Math.Clamp(shadow.OffsetY, -200, 200)
                }),
                Child = control
            };
        }

        if (CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Mask) is { } mask)
        {
            var brush = CustomSplashMaskRenderer.CreateFeatureBrush(mask, context);
            if (brush != null)
            {
                control.OpacityMask = brush;
            }
        }

        return control;
    }

    private static Color ParseColor(string? value, Color fallback) =>
        CustomSplashStyleValues.IsValidColor(value)
            ? Color.Parse(value!.Trim())
            : fallback;
}
