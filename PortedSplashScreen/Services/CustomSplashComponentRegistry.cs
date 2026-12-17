using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>组件私有属性在设置面板中使用的编辑器类型。</summary>
public enum CustomSplashPropertyEditor
{
    Text,
    PlaceholderText,
    Number,
    Color,
    Switch,
    Combo,
    Image,
    MaskImage
}

/// <summary>下拉选项：Value 写入模型，Display 显示在界面上。</summary>
public sealed record CustomSplashPropertyOption(string Value, string Display)
{
    public override string ToString() => Display;
}

/// <summary>一个组件私有属性的描述：如何读取、如何写入、用哪种编辑器。</summary>
public sealed record CustomSplashPropertyDescriptor(
    string Label,
    CustomSplashPropertyEditor Editor,
    Func<CustomSplashElement, object?> Get,
    Action<CustomSplashElement, object?> Set,
    IReadOnlyList<CustomSplashPropertyOption>? Options = null,
    double Min = double.MinValue,
    double Max = double.MaxValue,
    string? Hint = null);

/// <summary>组件元数据：类型、显示名、默认值与私有属性。</summary>
public sealed record CustomSplashComponentDescriptor(
    string Kind,
    string DisplayName,
    Func<CustomSplashElement> CreateDefault,
    IReadOnlyList<CustomSplashPropertyDescriptor> Properties);

/// <summary>
/// 自定义启动画面的组件注册表。新增控件时在这里登记，设计器的“添加元素”、默认值与
/// 右侧属性面板都从这里取，避免在多个 switch 中重复维护。
/// </summary>
public static class CustomSplashComponentRegistry
{
    private static readonly IReadOnlyList<CustomSplashPropertyOption> StretchOptions =
        CustomSplashStyleValues.Stretches
            .Select(value => new CustomSplashPropertyOption(
                value, CustomSplashStyleValues.GetStretchDisplayName(value)))
            .ToList();

    private static readonly IReadOnlyList<CustomSplashPropertyOption> ShapeOptions =
    [
        new("Rect", "矩形"),
        new("Ellipse", "椭圆")
    ];

    private static readonly IReadOnlyList<CustomSplashPropertyOption> MaskShapeOptions =
    [
        new("Linear", "线性渐变"),
        new("Radial", "径向渐变")
    ];

    private static readonly IReadOnlyList<CustomSplashPropertyOption> WeightOptions =
        CustomSplashStyleValues.Weights
            .Select(value => new CustomSplashPropertyOption(value, value))
            .ToList();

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
        },
        [
            new("文字", CustomSplashPropertyEditor.PlaceholderText,
                e => e.Text, (e, v) => e.Text = v as string ?? ""),
            new("字号", CustomSplashPropertyEditor.Number,
                e => e.FontSize, (e, v) => e.FontSize = Math.Max(1, AsDouble(v)), Min: 1),
            new("字重", CustomSplashPropertyEditor.Combo,
                e => CustomSplashStyleValues.NormalizeWeight(e.FontWeight),
                (e, v) => e.FontWeight = v as string ?? "Normal", WeightOptions),
            new("斜体", CustomSplashPropertyEditor.Switch,
                e => e.Italic, (e, v) => e.Italic = v is true),
            new("颜色", CustomSplashPropertyEditor.Color,
                e => e.Foreground, (e, v) => e.Foreground = v as string ?? "#FFFFFFFF")
        ]),
        new(CustomSplashElement.KindImage, "图片", () => new CustomSplashElement
        {
            Width = 240,
            Height = 160
        },
        [
            new("图片", CustomSplashPropertyEditor.Image,
                e => e.ImageKey, (e, v) => e.ImageKey = v as string ?? "",
                Hint: "视频会在设置页预览和真实启动时播放，设计器中显示为占位。本地资源只记录原路径，导出 ZIP 时再打包；网络地址会缓存但不会写入导出包。"),
            new("填充方式", CustomSplashPropertyEditor.Combo,
                e => CustomSplashStyleValues.NormalizeStretch(e.Stretch),
                (e, v) => e.Stretch = v as string ?? "Uniform", StretchOptions)
        ]),
        new(CustomSplashElement.KindShape, "图形", () => new CustomSplashElement
        {
            Width = 160,
            Height = 120,
            Shape = "Rect",
            Foreground = "#FF4CC2FF"
        },
        [
            new("图形", CustomSplashPropertyEditor.Combo,
                e => CustomSplashStyleValues.NormalizeShape(e.Shape),
                (e, v) => e.Shape = v as string ?? "Rect", ShapeOptions),
            new("颜色", CustomSplashPropertyEditor.Color,
                e => e.Foreground, (e, v) => e.Foreground = v as string ?? "#FF4CC2FF")
        ]),
        new(CustomSplashElement.KindProgress, "进度条", () => new CustomSplashElement
        {
            Width = 320,
            Height = 10,
            CornerRadius = 5,
            Foreground = "#FF4CC2FF",
            TrackColor = "#33FFFFFF"
        },
        [
            new("进度色", CustomSplashPropertyEditor.Color,
                e => e.Foreground, (e, v) => e.Foreground = v as string ?? "#FF4CC2FF"),
            new("轨道色", CustomSplashPropertyEditor.Color,
                e => e.TrackColor, (e, v) => e.TrackColor = v as string ?? "#33FFFFFF")
        ]),
        new(CustomSplashElement.KindMask, "蒙版", () => new CustomSplashElement
        {
            Width = 320,
            Height = 320,
            MaskShape = "Linear",
            MaskAngle = 0,
            Foreground = "#CC000000",
            MaskEndColor = "#00000000"
        },
        [
            new("蒙版图片", CustomSplashPropertyEditor.MaskImage,
                e => e.ImageKey, (e, v) => e.ImageKey = v as string ?? ""),
            new("蒙版类型", CustomSplashPropertyEditor.Combo,
                e => CustomSplashStyleValues.NormalizeMask(e.MaskShape),
                (e, v) => e.MaskShape = v as string ?? "Linear", MaskShapeOptions),
            new("起始色", CustomSplashPropertyEditor.Color,
                e => e.Foreground, (e, v) => e.Foreground = v as string ?? "#CC000000"),
            new("结束色", CustomSplashPropertyEditor.Color,
                e => e.MaskEndColor, (e, v) => e.MaskEndColor = v as string ?? "#00000000"),
            new("角度", CustomSplashPropertyEditor.Number,
                e => e.MaskAngle, (e, v) => e.MaskAngle = Math.Clamp(AsDouble(v), -360, 360),
                Min: -360, Max: 360),
            new("动态旋转", CustomSplashPropertyEditor.Switch,
                e => e.MaskAnimate, (e, v) => e.MaskAnimate = v is true),
            new("黑白反转", CustomSplashPropertyEditor.Switch,
                e => e.MaskInvert, (e, v) => e.MaskInvert = v is true)
        ])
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

    private static double AsDouble(object? value) => value switch
    {
        double number => number,
        float number => number,
        int number => number,
        long number => number,
        _ => 0
    };
}
