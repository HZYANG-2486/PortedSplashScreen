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

    /// <summary>单个元素允许的最大特性数量。</summary>
    public const int MaxFeatures = 24;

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

    public static string Serialize(CustomSplashStyle style)
    {
        // 写文件前把扁平字段与特性同步，并补上旧元素缺失的特性
        CustomSplashStyleMigration.Upgrade(style);
        return JsonSerializer.Serialize(style, Options);
    }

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

        if (parsed.SchemaVersion <= 0)
        {
            parsed.SchemaVersion = 1;
        }

        if (parsed.SchemaVersion > CustomSplashStyle.CurrentSchemaVersion)
        {
            error = $"不支持的样式版本：{parsed.SchemaVersion}。";
            return false;
        }

        // v1 没有 features：从扁平字段派生；v2 也做一次归一化，保证两套字段一致
        CustomSplashStyleMigration.Upgrade(parsed);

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
        if (style.SchemaVersion < 1 ||
            style.SchemaVersion > CustomSplashStyle.CurrentSchemaVersion)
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

        if (style.Images == null || style.Images.Count > MaxImages ||
            style.Images.Any(string.IsNullOrWhiteSpace))
        {
            return "图片列表不能超过 50 项且不能包含空路径。";
        }

        if (style.Elements == null)
        {
            return "元素列表不能为空。";
        }

        if (style.Elements.Count > MaxElements)
        {
            return "元素数量不能超过 200 个。";
        }

        foreach (var element in style.Elements)
        {
            if (element == null)
            {
                return "元素不能为空。";
            }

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
            (element.Text?.Length ?? 0) > 2000)
        {
            return "文字元素内容不能超过 2000 个字符。";
        }

        if ((element.FontFamily?.Length ?? 0) > 200)
        {
            return "字体名称不能超过 200 个字符。";
        }

        if (element.Kind.Equals(CustomSplashElement.KindImage, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(element.ImageKey) &&
            !images.Contains(element.ImageKey, StringComparer.Ordinal))
        {
            return $"图片元素引用了不存在的图片：{element.ImageKey}。";
        }

        if (element.Features == null)
        {
            return "元素的特性列表不能为空。";
        }

        if (element.Features.Count > MaxFeatures)
        {
            return $"单个元素的特性数量不能超过 {MaxFeatures} 个。";
        }

        foreach (var feature in element.Features)
        {
            var featureError = ValidateFeature(feature, images);
            if (featureError != null)
            {
                return featureError;
            }
        }

        return null;
    }

    private static string? ValidateFeature(ElementFeature feature, IReadOnlyCollection<string> images)
    {
        if (feature == null)
        {
            return "特性不能为空。";
        }

        var kind = CustomSplashFeatureRegistry.NormalizeKind(feature.Kind);
        if (string.IsNullOrEmpty(kind))
        {
            return "特性类型不能为空。";
        }

        switch (kind)
        {
            case CustomSplashFeatureKinds.Corner:
                if (!IsInRange(feature.Radius, 0, 1000))
                {
                    return "圆角特性半径必须在 0~1000 之间。";
                }

                break;

            case CustomSplashFeatureKinds.Opacity:
                if (!IsInRange(feature.Value, 0, 1))
                {
                    return "不透明度特性必须在 0~1 之间。";
                }

                break;

            case CustomSplashFeatureKinds.Rotate:
                if (!IsInRange(feature.Angle, -180, 180))
                {
                    return "旋转特性角度必须在 -180~180 之间。";
                }

                break;

            case CustomSplashFeatureKinds.Shadow:
                if (!CustomSplashStyleValues.IsValidColor(feature.Color) ||
                    !IsInRange(feature.Blur, 0, 200) ||
                    !IsInRange(feature.OffsetX, -200, 200) ||
                    !IsInRange(feature.OffsetY, -200, 200))
                {
                    return "阴影特性的颜色、模糊或偏移超出范围。";
                }

                break;

            case CustomSplashFeatureKinds.Outline:
                if (!CustomSplashStyleValues.IsValidColor(feature.Color) ||
                    !IsInRange(feature.Thickness, 0, 50))
                {
                    return "描边特性的颜色或宽度超出范围。";
                }

                break;

            case CustomSplashFeatureKinds.Mask:
                var maskMode = CustomSplashStyleValues.NormalizeFeatureMask(feature.Mode);
                if (!IsInRange(feature.Angle, -360, 360))
                {
                    return "蒙版特性的角度必须在 -360~360 之间。";
                }

                if (maskMode == "Image")
                {
                    if (!string.IsNullOrWhiteSpace(feature.ImageKey) &&
                        !images.Contains(feature.ImageKey, StringComparer.Ordinal))
                    {
                        return $"蒙版特性引用了不存在的图片：{feature.ImageKey}。";
                    }
                }
                else if (!CustomSplashStyleValues.IsValidColor(feature.Color) ||
                         !CustomSplashStyleValues.IsValidColor(feature.EndColor))
                {
                    return "蒙版特性的起始色或结束色无效。";
                }

                break;
        }

        // 未知特性保留但不校验，便于新版本样式在旧版本中继续编辑
        return null;
    }

    private static bool IsInRange(double value, double min, double max) =>
        double.IsFinite(value) && value >= min && value <= max;
}
