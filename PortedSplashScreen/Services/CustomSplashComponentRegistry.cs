using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>组件元数据：类型、显示名与新增元素时的默认值。</summary>
public sealed record CustomSplashComponentDescriptor(
    string Kind,
    string DisplayName,
    Func<CustomSplashElement> CreateDefault);

/// <summary>
/// 自定义启动画面的组件注册表。新增控件时在这里登记，设计器的“添加元素”和默认值都从这里取。
/// </summary>
public static class CustomSplashComponentRegistry
{
    /// <summary>按显示顺序排列的组件。</summary>
    public static readonly IReadOnlyList<CustomSplashComponentDescriptor> All =
    [
        new(CustomSplashElement.KindText, "文字", () => new CustomSplashElement
        {
            Width = 240,
            Height = 44,
            Text = "新文字",
            FontSize = 24,
            Foreground = "#FFFFFFFF"
        }),
        new(CustomSplashElement.KindImage, "图片", () => new CustomSplashElement
        {
            Width = 240,
            Height = 160
        }),
        new(CustomSplashElement.KindShape, "图形", () => new CustomSplashElement
        {
            Width = 160,
            Height = 120,
            Shape = "Rect",
            Foreground = "#FF4CC2FF"
        }),
        new(CustomSplashElement.KindProgress, "进度条", () => new CustomSplashElement
        {
            Width = 320,
            Height = 10,
            CornerRadius = 5,
            Foreground = "#FF4CC2FF",
            TrackColor = "#33FFFFFF"
        }),
        new(CustomSplashElement.KindMask, "蒙版", () => new CustomSplashElement
        {
            Width = 320,
            Height = 320,
            MaskShape = "Linear",
            MaskAngle = 0,
            Foreground = "#CC000000",
            MaskEndColor = "#00000000"
        })
    ];

    /// <summary>查找组件描述符；未知类型回退到文字。</summary>
    public static CustomSplashComponentDescriptor Get(string? kind) =>
        All.FirstOrDefault(item => item.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))
        ?? All[0];

    /// <summary>创建带位置与层级的默认元素。</summary>
    public static CustomSplashElement Create(string kind, double x, double y, int layer)
    {
        var descriptor = Get(kind);
        var element = descriptor.CreateDefault();
        element.Kind = descriptor.Kind;
        element.X = x;
        element.Y = y;
        element.Layer = layer;
        return element;
    }

    /// <summary>组件的中文显示名。</summary>
    public static string GetDisplayName(string? kind) => Get(kind).DisplayName;
}
