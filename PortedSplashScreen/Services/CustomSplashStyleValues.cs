namespace PortedSplashScreen.Services;

/// <summary>
/// 自定义样式文件中可枚举取值的归一化与校验，不依赖 Avalonia，便于单元测试。
/// </summary>
public static class CustomSplashStyleValues
{
    /// <summary>支持的字重名称。</summary>
    public static readonly string[] Weights = ["Light", "Normal", "SemiBold", "Bold", "Black"];

    /// <summary>支持的图片填充方式。</summary>
    public static readonly string[] Stretches = ["None", "Fill", "UniformToFill", "Uniform", "Tile"];

    /// <summary>填充方式的中文显示名，键与 <see cref="Stretches"/> 中的值一致。</summary>
    public static readonly IReadOnlyDictionary<string, string> StretchDisplayNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["None"] = "居中",
            ["Fill"] = "拉伸",
            ["UniformToFill"] = "填充",
            ["Uniform"] = "适应",
            ["Tile"] = "平铺"
        };

    /// <summary>支持的图形类型。</summary>
    public static readonly string[] Shapes = ["Rect", "Ellipse"];

    /// <summary>支持的蒙版渐变类型。</summary>
    public static readonly string[] MaskShapes = ["Linear", "Radial"];

    /// <summary>把填充方式转为中文显示名，未知时返回“适应”。</summary>
    public static string GetStretchDisplayName(string? value) =>
        StretchDisplayNames.TryGetValue(NormalizeStretch(value), out var display) ? display : "适应";

    /// <summary>把任意字重名称归一化为支持的取值，未知时返回 Normal。</summary>
    public static string NormalizeWeight(string? value) => Normalize(value, Weights, "Normal");

    /// <summary>把任意填充方式归一化为支持的取值，未知时返回 Uniform。</summary>
    public static string NormalizeStretch(string? value) => Normalize(value, Stretches, "Uniform");

    /// <summary>把任意图形类型归一化为支持的取值，未知时返回 Rect。</summary>
    public static string NormalizeShape(string? value) => Normalize(value, Shapes, "Rect");

    /// <summary>把任意蒙版类型归一化为支持的取值，未知时返回 Linear。</summary>
    public static string NormalizeMask(string? value) => Normalize(value, MaskShapes, "Linear");

    /// <summary>把进度限制在 0~1。</summary>
    public static double NormalizeProgress(double progress) =>
        double.IsNaN(progress) ? 0 : Math.Clamp(progress, 0, 1);

    /// <summary>计算进度条填充宽度。</summary>
    public static double ProgressFillWidth(double width, double progress) =>
        Math.Max(0, width) * NormalizeProgress(progress);

    /// <summary>
    /// 把 BGRA 像素转换为图片蒙版的透明度：黑色不透明、白色透明，可反转，
    /// 并与原图透明度相乘，避免透明背景被当成黑色而整块显示。
    /// </summary>
    public static byte MaskAlphaFromBgra(byte blue, byte green, byte red, byte alpha, bool invert)
    {
        var luminance = (int)Math.Round(0.2126 * red + 0.7152 * green + 0.0722 * blue);
        var shade = invert ? luminance : 255 - luminance;
        var scaled = shade * (alpha / 255d);
        return (byte)Math.Clamp((int)Math.Round(scaled), 0, 255);
    }

    /// <summary>把坐标吸附到指定精度的网格；精度小于等于 0 时返回原值。</summary>
    public static double SnapToGrid(double value, double gridSize) =>
        gridSize <= 0.0001 ? value : Math.Round(value / gridSize) * gridSize;

    /// <summary>归一化蒙版类型：Linear / Radial / Image。</summary>
    public static string NormalizeFeatureMask(string? mode) =>
        mode?.Trim().ToLowerInvariant() switch
        {
            "radial" => "Radial",
            "image" => "Image",
            _ => "Linear"
        };

    /// <summary>校验颜色是否为 <c>#RRGGBB</c> 或 <c>#AARRGGBB</c> 形式。</summary>
    public static bool IsValidColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return false;
        }

        var text = color.Trim();
        if (text.Length != 7 && text.Length != 9)
        {
            return false;
        }

        if (text[0] != '#')
        {
            return false;
        }

        for (var i = 1; i < text.Length; i++)
        {
            if (!Uri.IsHexDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static string Normalize(string? value, string[] allowed, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        foreach (var item in allowed)
        {
            if (string.Equals(item, value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return fallback;
    }
}
