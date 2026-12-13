using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>通用特性的元数据与读写辅助。纯逻辑，不依赖 Avalonia。</summary>
public sealed record CustomSplashFeatureDescriptor(string Kind, string DisplayName);

/// <summary>
/// 元素通用特性的注册表。渲染器与设计器都通过这里读取特性，避免各自维护一套类型判断。
/// </summary>
public static class CustomSplashFeatureRegistry
{
    /// <summary>当前支持在元素上叠加的通用特性。</summary>
    public static readonly IReadOnlyList<CustomSplashFeatureDescriptor> All =
    [
        new(CustomSplashFeatureKinds.Corner, "圆角"),
        new(CustomSplashFeatureKinds.Outline, "描边"),
        new(CustomSplashFeatureKinds.Shadow, "阴影"),
        new(CustomSplashFeatureKinds.Mask, "蒙版"),
        new(CustomSplashFeatureKinds.Opacity, "不透明度"),
        new(CustomSplashFeatureKinds.Rotate, "旋转")
    ];

    /// <summary>按类型查找已启用的特性。</summary>
    public static ElementFeature? Find(CustomSplashElement element, string kind)
    {
        var normalized = NormalizeKind(kind);
        foreach (var feature in element.Features)
        {
            if (feature != null && feature.Enabled &&
                NormalizeKind(feature.Kind).Equals(normalized, StringComparison.OrdinalIgnoreCase))
            {
                return feature;
            }
        }

        return null;
    }

    /// <summary>按类型查找特性，不存在时创建一个并加入元素。</summary>
    public static ElementFeature Ensure(CustomSplashElement element, string kind)
    {
        var normalized = NormalizeKind(kind);
        foreach (var feature in element.Features)
        {
            if (feature != null &&
                NormalizeKind(feature.Kind).Equals(normalized, StringComparison.OrdinalIgnoreCase))
            {
                feature.Enabled = true;
                return feature;
            }
        }

        var created = new ElementFeature { Kind = normalized };
        element.Features.Add(created);
        return created;
    }

    /// <summary>移除指定类型的特性，返回是否确实移除。</summary>
    public static bool Remove(CustomSplashElement element, string kind)
    {
        var normalized = NormalizeKind(kind);
        return element.Features.RemoveAll(
            feature => feature != null &&
                       NormalizeKind(feature.Kind).Equals(normalized, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    /// <summary>读取元素圆角：优先使用特性，其次使用旧字段。</summary>
    public static double GetCornerRadius(CustomSplashElement element) =>
        Find(element, CustomSplashFeatureKinds.Corner)?.Radius ?? element.CornerRadius;

    /// <summary>读取元素不透明度：优先使用特性，其次使用旧字段。</summary>
    public static double GetOpacity(CustomSplashElement element) =>
        Find(element, CustomSplashFeatureKinds.Opacity)?.Value ?? element.Opacity;

    /// <summary>读取元素旋转角度：优先使用特性，其次使用旧字段。</summary>
    public static double GetRotation(CustomSplashElement element) =>
        Find(element, CustomSplashFeatureKinds.Rotate)?.Angle ?? element.Rotation;

    /// <summary>把特性类型归一化为小写并去掉空白；未知类型保持小写形式。</summary>
    public static string NormalizeKind(string? kind) =>
        string.IsNullOrWhiteSpace(kind) ? "" : kind.Trim().ToLowerInvariant();
}
