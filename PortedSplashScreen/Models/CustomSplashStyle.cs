namespace PortedSplashScreen.Models;

/// <summary>
/// 可导出的自定义启动画面样式。通过 <c>CustomSplashStyleSerializer</c> 保存为 JSON 样式文件。
/// </summary>
public sealed class CustomSplashStyle
{
    /// <summary>当前样式文件格式版本。</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>样式文件格式版本，用于后续兼容处理。</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>样式唯一标识，导入时用于覆盖同名样式。</summary>
    public string Id { get; set; } = "";

    /// <summary>显示名称。</summary>
    public string Name { get; set; } = "";

    /// <summary>画布宽度（DIP）。</summary>
    public double Width { get; set; } = 640;

    /// <summary>画布高度（DIP）。</summary>
    public double Height { get; set; } = 400;

    /// <summary>背景颜色，<c>#AARRGGBB</c> 格式。</summary>
    public string BackgroundColor { get; set; } = "#FFFFFFFF";

    /// <summary>背景图片路径或 URL；为空时只使用纯色背景。</summary>
    public string? BackgroundImage { get; set; }

    /// <summary>画布圆角，0 表示直角。</summary>
    public double CornerRadius { get; set; }

    /// <summary>
    /// 该样式可选的图片集合。元素通过 <see cref="CustomSplashElement.ImageKey"/> 引用，
    /// 用户可以替换为自己的图片，不会影响样式文件结构。
    /// </summary>
    public List<string> Images { get; set; } = [];

    /// <summary>画布上的元素，按列表顺序绘制后再按层级排序。</summary>
    public List<CustomSplashElement> Elements { get; set; } = [];
}

/// <summary>
/// 自定义启动画面中的一个元素，支持文字、图片、图形与进度条。
/// </summary>
public sealed class CustomSplashElement
{
    /// <summary>文本。</summary>
    public const string KindText = "text";

    /// <summary>图片，通过 <see cref="ImageKey"/> 引用样式中的图片集合。</summary>
    public const string KindImage = "image";

    /// <summary>纯色矩形或圆形。</summary>
    public const string KindShape = "shape";

    /// <summary>随启动进度变化的进度条。</summary>
    public const string KindProgress = "progress";

    /// <summary>渐变蒙版，用于压暗或提亮背景的某一部分。</summary>
    public const string KindMask = "mask";

    /// <summary>元素类型，见 <see cref="KindText"/> 等常量。</summary>
    public string Kind { get; set; } = KindText;

    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 100;
    public double Height { get; set; } = 24;

    /// <summary>偏转角度，正值为顺时针。</summary>
    public double Rotation { get; set; }

    /// <summary>不透明度，0~1。</summary>
    public double Opacity { get; set; } = 1;

    /// <summary>层级，数值大的绘制在上层。</summary>
    public int Layer { get; set; }

    /// <summary>文本内容，支持 <c>{SplashStatus}</c> 等占位符。</summary>
    public string Text { get; set; } = "";

    public string FontFamily { get; set; } = "";

    public double FontSize { get; set; } = 16;

    /// <summary>字重名称：Light、Normal、SemiBold、Bold、Black。</summary>
    public string FontWeight { get; set; } = "Normal";

    public bool Italic { get; set; }

    /// <summary>文字或图形颜色，<c>#AARRGGBB</c> 格式。</summary>
    public string Foreground { get; set; } = "#FF000000";

    /// <summary>引用 <see cref="CustomSplashStyle.Images"/> 中的路径或 URL。</summary>
    public string ImageKey { get; set; } = "";

    /// <summary>图片填充方式：Uniform、UniformToFill、Fill。</summary>
    public string Stretch { get; set; } = "Uniform";

    /// <summary>图形类型：Rect 或 Ellipse。</summary>
    public string Shape { get; set; } = "Rect";

    /// <summary>图形/进度条圆角。</summary>
    public double CornerRadius { get; set; }

    /// <summary>进度条底槽颜色。</summary>
    public string TrackColor { get; set; } = "#33808080";

    /// <summary>蒙版渐变类型：Linear（线性）或 Radial（径向）。</summary>
    public string MaskShape { get; set; } = "Linear";

    /// <summary>线性蒙版的渐变角度，单位度，0 表示从左到右。</summary>
    public double MaskAngle { get; set; }

    /// <summary>蒙版的结束颜色，通常保留透明度让背景透出。</summary>
    public string MaskEndColor { get; set; } = "#00000000";

    /// <summary>蒙版是否缓慢旋转，形成动态光影效果。</summary>
    public bool MaskAnimate { get; set; }

    /// <summary>使用图片作为蒙版时，是否反转黑白区域。</summary>
    public bool MaskInvert { get; set; }

    /// <summary>
    /// 应用到该元素上的通用特性，例如圆角、阴影、描边、透明度与旋转。
    /// 旧样式没有该字段时，由 <c>CustomSplashStyleMigration</c> 从扁平字段派生。
    /// </summary>
    public List<ElementFeature> Features { get; set; } = [];
}
