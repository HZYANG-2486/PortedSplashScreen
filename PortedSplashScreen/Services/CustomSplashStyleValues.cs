namespace PortedSplashScreen.Services;

/// <summary>
/// 自定义样式文件中可枚举取值的归一化与校验，不依赖 Avalonia，便于单元测试。
/// </summary>
public static class CustomSplashStyleValues
{
    /// <summary>支持的字重名称。</summary>
    public static readonly string[] Weights = ["Light", "Normal", "SemiBold", "Bold", "Black"];

    /// <summary>支持的图片填充方式。</summary>
    public static readonly string[] Stretches = ["Uniform", "UniformToFill", "Fill"];

    /// <summary>支持的图形类型。</summary>
    public static readonly string[] Shapes = ["Rect", "Ellipse"];

    /// <summary>把任意字重名称归一化为支持的取值，未知时返回 Normal。</summary>
    public static string NormalizeWeight(string? value) => Normalize(value, Weights, "Normal");

    /// <summary>把任意填充方式归一化为支持的取值，未知时返回 Uniform。</summary>
    public static string NormalizeStretch(string? value) => Normalize(value, Stretches, "Uniform");

    /// <summary>把任意图形类型归一化为支持的取值，未知时返回 Rect。</summary>
    public static string NormalizeShape(string? value) => Normalize(value, Shapes, "Rect");

    /// <summary>把进度限制在 0~1。</summary>
    public static double NormalizeProgress(double progress) =>
        double.IsNaN(progress) ? 0 : Math.Clamp(progress, 0, 1);

    /// <summary>计算进度条填充宽度。</summary>
    public static double ProgressFillWidth(double width, double progress) =>
        Math.Max(0, width) * NormalizeProgress(progress);

    /// <summary>
    /// 校验颜色是否为 <c>#RRGGBB</c> 或 <c>#AARRGGBB</c> 形式。
    /// </summary>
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
