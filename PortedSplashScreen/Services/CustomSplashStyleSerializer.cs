using System.Text.Json;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 自定义启动画面样式文件的读写与校验。样式文件是纯 JSON，可直接分享给其他人的 ClassIsland。
/// </summary>
public static class CustomSplashStyleSerializer
{
    /// <summary>样式文件的最大长度，避免导入异常大的文件。</summary>
    public const int MaxFileBytes = 256 * 1024;

    /// <summary>单个样式允许的最大元素数量。</summary>
    public const int MaxElements = 200;

    /// <summary>单个样式允许的最大图片数量。</summary>
    public const int MaxImages = 50;

    private static readonly string[] AllowedKinds =
    [
        CustomSplashElement.KindText,
        CustomSplashElement.KindImage,
        CustomSplashElement.KindShape,
        CustomSplashElement.KindProgress,
        CustomSplashElement.KindMask
    ];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize(CustomSplashStyle style) =>
        JsonSerializer.Serialize(style, Options);

    /// <summary>
    /// 解析并校验样式文件。
    /// </summary>
    public static bool TryDeserialize(string json, out CustomSplashStyle? style, out string? error)
    {
        style = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "样式文件为空。";
            return false;
        }

        if (json.Length > MaxFileBytes)
        {
            error = "样式文件过大。";
            return false;
        }

        CustomSplashStyle? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<CustomSplashStyle>(json, Options);
        }
        catch (Exception)
        {
            error = "样式文件不是有效的 JSON。";
            return false;
        }

        if (parsed == null)
        {
            error = "样式文件内容为空。";
            return false;
        }

        error = Validate(parsed);
        if (error != null)
        {
            return false;
        }

        style = parsed;
        return true;
    }

    /// <summary>
    /// 校验样式内容，合法时返回 <see langword="null"/>。
    /// </summary>
    public static string? Validate(CustomSplashStyle style)
    {
        if (style.SchemaVersion != CustomSplashStyle.CurrentSchemaVersion)
        {
            return $"不支持的样式版本：{style.SchemaVersion}。";
        }

        if (string.IsNullOrWhiteSpace(style.Id) || style.Id.Length > 64)
        {
            return "样式 Id 不能为空且不超过 64 个字符。";
        }

        if (string.IsNullOrWhiteSpace(style.Name) || style.Name.Length > 64)
        {
            return "样式名称不能为空且不超过 64 个字符。";
        }

        if (!IsInRange(style.Width, 1, 4096) || !IsInRange(style.Height, 1, 4096))
        {
            return "画布尺寸必须在 1~4096 之间。";
        }

        if (!IsInRange(style.CornerRadius, 0, 1000))
        {
            return "画布圆角必须在 0~1000 之间。";
        }

        if (style.Images.Count > MaxImages || style.Images.Any(string.IsNullOrWhiteSpace))
        {
            return "图片列表不能超过 50 项且不能包含空路径。";
        }

        if (style.Elements.Count > MaxElements)
        {
            return "元素数量不能超过 200 个。";
        }

        foreach (var element in style.Elements)
        {
            var elementError = ValidateElement(element, style.Images);
            if (elementError != null)
            {
                return elementError;
            }
        }

        return null;
    }

    private static string? ValidateElement(CustomSplashElement element, IReadOnlyCollection<string> images)
    {
        if (!AllowedKinds.Contains(element.Kind, StringComparer.OrdinalIgnoreCase))
        {
            return $"不支持的元素类型：{element.Kind}。";
        }

        if (!IsInRange(element.Width, 0.1, 4096) || !IsInRange(element.Height, 0.1, 4096))
        {
            return "元素尺寸必须大于 0 且不超过 4096。";
        }

        if (!IsInRange(element.Opacity, 0, 1) || !IsInRange(element.Rotation, -180, 180))
        {
            return "元素透明度或旋转角度超出范围。";
        }

        if (element.Kind.Equals(CustomSplashElement.KindText, StringComparison.OrdinalIgnoreCase) &&
            element.Text.Length > 2000)
        {
            return "文字元素内容不能超过 2000 个字符。";
        }

        if (element.Kind.Equals(CustomSplashElement.KindImage, StringComparison.OrdinalIgnoreCase) &&
            !images.Contains(element.ImageKey, StringComparer.Ordinal))
        {
            return $"图片元素引用了不存在的图片：{element.ImageKey}。";
        }

        return null;
    }

    private static bool IsInRange(double value, double min, double max) =>
        double.IsFinite(value) && value >= min && value <= max;
}
