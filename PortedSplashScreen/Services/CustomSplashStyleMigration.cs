using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 样式文件版本迁移与扁平字段/特性字段的双向同步。纯逻辑，便于单元测试。
/// </summary>
public static class CustomSplashStyleMigration
{
    /// <summary>
    /// 把样式升级到当前版本：没有特性的旧元素从扁平字段派生特性，
    /// 已有特性的元素把特性值同步回扁平字段，保证旧版本读取时外观一致。
    /// </summary>
    public static void Upgrade(CustomSplashStyle style)
    {
        style.Images ??= [];
        style.Elements ??= [];
        style.Elements.RemoveAll(element => element == null);

        foreach (var element in style.Elements)
        {
            UpgradeElement(element);
        }

        style.SchemaVersion = CustomSplashStyle.CurrentSchemaVersion;
    }

    /// <summary>升级单个元素。</summary>
    public static void UpgradeElement(CustomSplashElement element)
    {
        element.Features ??= [];
        NormalizeFeatures(element);

        // 已有特性的元素：特性优先，把值写回扁平字段，供旧版本读取
        SyncLegacyFields(element);

        // 没有对应特性的旧元素：从扁平字段派生
        if (Find(element, CustomSplashFeatureKinds.Opacity) == null &&
            Math.Abs(element.Opacity - 1) > 0.0001)
        {
            CustomSplashFeatureRegistry.Ensure(element, CustomSplashFeatureKinds.Opacity).Value =
                Math.Clamp(element.Opacity, 0, 1);
        }

        if (Find(element, CustomSplashFeatureKinds.Rotate) == null &&
            Math.Abs(element.Rotation) > 0.0001)
        {
            CustomSplashFeatureRegistry.Ensure(element, CustomSplashFeatureKinds.Rotate).Angle =
                Math.Clamp(element.Rotation, -180, 180);
        }

        if (Find(element, CustomSplashFeatureKinds.Corner) == null && element.CornerRadius > 0.0001)
        {
            CustomSplashFeatureRegistry.Ensure(element, CustomSplashFeatureKinds.Corner).Radius =
                Math.Clamp(element.CornerRadius, 0, 1000);
        }
    }

    /// <summary>把特性值同步回旧字段；未启用的特性不参与。</summary>
    public static void SyncLegacyFields(CustomSplashElement element)
    {
        if (Find(element, CustomSplashFeatureKinds.Opacity) is { } opacity)
        {
            element.Opacity = Math.Clamp(opacity.Value, 0, 1);
        }

        if (Find(element, CustomSplashFeatureKinds.Rotate) is { } rotate)
        {
            element.Rotation = Math.Clamp(rotate.Angle, -180, 180);
        }

        if (Find(element, CustomSplashFeatureKinds.Corner) is { } corner)
        {
            element.CornerRadius = Math.Clamp(corner.Radius, 0, 1000);
        }
    }

    private static void NormalizeFeatures(CustomSplashElement element)
    {
        if (element.Features.Count == 0)
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        element.Features.RemoveAll(feature =>
        {
            if (feature == null)
            {
                return true;
            }

            feature.Kind = CustomSplashFeatureRegistry.NormalizeKind(feature.Kind);
            return string.IsNullOrEmpty(feature.Kind) || !seen.Add(feature.Kind);
        });
    }

    private static ElementFeature? Find(CustomSplashElement element, string kind) =>
        CustomSplashFeatureRegistry.Find(element, kind);
}
