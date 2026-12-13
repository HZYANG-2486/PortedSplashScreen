using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortedSplashScreen.Models;

/// <summary>可应用到任意元素上的通用特性类型。</summary>
public static class CustomSplashFeatureKinds
{
    /// <summary>圆角裁剪。</summary>
    public const string Corner = "corner";

    /// <summary>投影。</summary>
    public const string Shadow = "shadow";

    /// <summary>描边。</summary>
    public const string Outline = "outline";

    /// <summary>整体不透明度。</summary>
    public const string Opacity = "opacity";

    /// <summary>旋转。</summary>
    public const string Rotate = "rotate";

    /// <summary>
    /// 蒙版特性。当前仍以独立元素实现，保留该类型用于后续把蒙版叠加到任意元素。
    /// </summary>
    public const string Mask = "mask";
}

/// <summary>
/// 应用到元素上的一个通用特性。不同特性只使用其中一部分字段，未使用字段保持默认值，
/// 这样样式文件结构稳定，也便于后续扩展。
/// </summary>
public sealed class ElementFeature
{
    /// <summary>特性类型，见 <see cref="CustomSplashFeatureKinds"/>。</summary>
    public string Kind { get; set; } = "";

    /// <summary>是否启用；禁用时保留配置但不参与渲染。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>不透明度特性的取值，0~1。</summary>
    public double Value { get; set; }

    /// <summary>旋转特性的角度，单位度。</summary>
    public double Angle { get; set; }

    /// <summary>圆角特性的半径。</summary>
    public double Radius { get; set; }

    /// <summary>阴影或描边颜色，<c>#AARRGGBB</c> 格式。</summary>
    public string Color { get; set; } = "#00000000";

    /// <summary>阴影模糊半径。</summary>
    public double Blur { get; set; }

    /// <summary>阴影水平偏移。</summary>
    public double OffsetX { get; set; }

    /// <summary>阴影垂直偏移。</summary>
    public double OffsetY { get; set; }

    /// <summary>描边宽度。</summary>
    public double Thickness { get; set; }

    /// <summary>蒙版模式：Linear 或 Radial。</summary>
    public string Mode { get; set; } = "";

    /// <summary>蒙版结束色。</summary>
    public string EndColor { get; set; } = "#00000000";

    /// <summary>图片蒙版引用的图片。</summary>
    public string ImageKey { get; set; } = "";

    /// <summary>图片蒙版是否反转黑白。</summary>
    public bool Invert { get; set; }

    /// <summary>蒙版是否动态旋转。</summary>
    public bool Animate { get; set; }

    /// <summary>保留未知字段，避免新版本特性在旧版本编辑后被静默删除。</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
