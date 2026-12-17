using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class CustomSplashStyleValuesTests
{
    [Fact]
    public void ReplacePlaceholders_ReplacesKnownKey()
    {
        var result = CustomSplashTextFormatter.ReplacePlaceholders(
            "正在加载 {SplashStatus}", new Dictionary<string, string?> { ["SplashStatus"] = "插件" });
        Assert.Equal("正在加载 插件", result);
    }

    [Fact]
    public void ReplacePlaceholders_KeepsUnknownPlaceholder()
    {
        var result = CustomSplashTextFormatter.ReplacePlaceholders(
            "{Version} / {Missing}", new Dictionary<string, string?> { ["Version"] = "1.0" });
        Assert.Equal("1.0 / {Missing}", result);
    }

    [Fact]
    public void ReplacePlaceholders_HandlesMultipleAndAdjacent()
    {
        var result = CustomSplashTextFormatter.ReplacePlaceholders(
            "{A}{B}-{A}", new Dictionary<string, string?> { ["A"] = "1", ["B"] = "2" });
        Assert.Equal("12-1", result);
    }

    [Fact]
    public void ReplacePlaceholders_IsCaseInsensitive()
    {
        var result = CustomSplashTextFormatter.ReplacePlaceholders(
            "{splashstatus}", new Dictionary<string, string?> { ["SplashStatus"] = "ok" });
        Assert.Equal("ok", result);
    }

    [Fact]
    public void ReplacePlaceholders_NullTextReturnsEmpty()
    {
        Assert.Equal("", CustomSplashTextFormatter.ReplacePlaceholders(null, null));
    }

    [Fact]
    public void ReplacePlaceholders_NoValuesReturnsOriginal()
    {
        Assert.Equal("{A}", CustomSplashTextFormatter.ReplacePlaceholders("{A}", null));
    }

    [Fact]
    public void ReplacePlaceholders_NullValueBecomesEmpty()
    {
        var result = CustomSplashTextFormatter.ReplacePlaceholders(
            "x{A}y", new Dictionary<string, string?> { ["A"] = null });
        Assert.Equal("xy", result);
    }

    [Theory]
    [InlineData("Light", "Light")]
    [InlineData("bold", "Bold")]
    [InlineData("Black", "Black")]
    [InlineData("unknown", "Normal")]
    [InlineData(null, "Normal")]
    public void NormalizeWeight_MapsSupportedValues(string? input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeWeight(input));
    }

    [Theory]
    [InlineData("UniformToFill", "UniformToFill")]
    [InlineData("fill", "Fill")]
    [InlineData("tile", "Tile")]
    [InlineData("none", "None")]
    [InlineData("stretch", "Uniform")]
    public void NormalizeStretch_MapsSupportedValues(string input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeStretch(input));
    }

    [Theory]
    [InlineData("None", "居中")]
    [InlineData("Fill", "拉伸")]
    [InlineData("UniformToFill", "填充")]
    [InlineData("Uniform", "适应")]
    [InlineData("Tile", "平铺")]
    [InlineData("unknown", "适应")]
    public void GetStretchDisplayName_ReturnsChineseLabels(string input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.GetStretchDisplayName(input));
    }

    [Theory]
    [InlineData(null, "Uniform")]
    [InlineData("", "Uniform")]
    [InlineData("   ", "Uniform")]
    [InlineData("UniFormToFill", "UniformToFill")]
    public void NormalizeStretch_HandlesEmptyAndCaseInsensitiveValues(string? input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeStretch(input));
    }

    [Theory]
    [InlineData(null, "Linear")]
    [InlineData("", "Linear")]
    [InlineData("   ", "Linear")]
    [InlineData("RADIAL", "Radial")]
    public void NormalizeMask_HandlesEmptyAndCaseInsensitiveValues(string? input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeMask(input));
    }

    [Theory]
    [InlineData(null, "适应")]
    [InlineData("", "适应")]
    [InlineData("   ", "适应")]
    public void GetStretchDisplayName_FallsBackForEmptyValues(string? input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.GetStretchDisplayName(input));
    }

    [Theory]
    [InlineData(0, 0, 0, 255, false, 255)]      // 黑色 -> 完全显示蒙版
    [InlineData(255, 255, 255, 255, false, 0)]  // 白色 -> 完全透明
    [InlineData(128, 128, 128, 255, false, 127)]
    [InlineData(0, 0, 0, 255, true, 0)]
    [InlineData(255, 255, 255, 255, true, 255)]
    [InlineData(0, 0, 0, 0, false, 0)]          // 原图透明 -> 不显示
    [InlineData(255, 255, 255, 0, true, 0)]
    [InlineData(0, 0, 0, 128, false, 128)]      // 半透明黑色
    [InlineData(255, 255, 255, 128, true, 128)] // 半透明白色 + 反转
    [InlineData(0, 0, 255, 255, false, 201)]    // 纯红
    [InlineData(0, 255, 0, 255, false, 73)]     // 纯绿
    [InlineData(255, 0, 0, 255, false, 237)]    // 纯蓝
    public void MaskAlphaFromBgra_ComputesLuminanceAndKeepsSourceAlpha(
        int blue, int green, int red, int alpha, bool invert, int expected)
    {
        var actual = CustomSplashStyleValues.MaskAlphaFromBgra(
            (byte)blue, (byte)green, (byte)red, (byte)alpha, invert);
        Assert.Equal((byte)expected, actual);
    }

    [Fact]
    public void MaskAlphaFromBgra_AlwaysReturnsByteRange()
    {
        for (var value = 0; value <= 255; value += 17)
        {
            var normal = CustomSplashStyleValues.MaskAlphaFromBgra(
                (byte)value, (byte)value, (byte)value, 255, false);
            var inverted = CustomSplashStyleValues.MaskAlphaFromBgra(
                (byte)value, (byte)value, (byte)value, 255, true);
            Assert.InRange(normal, (byte)0, (byte)255);
            Assert.InRange(inverted, (byte)0, (byte)255);
        }
    }

    [Theory]
    [InlineData("Radial", "Radial")]
    [InlineData("linear", "Linear")]
    [InlineData("diagonal", "Linear")]
    public void NormalizeMask_MapsSupportedValues(string input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeMask(input));
    }

    [Theory]
    [InlineData("Ellipse", "Ellipse")]
    [InlineData("rect", "Rect")]
    [InlineData("star", "Rect")]
    public void NormalizeShape_MapsSupportedValues(string input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeShape(input));
    }

    [Theory]
    [InlineData("#FF000000", true)]
    [InlineData("#000000", true)]
    [InlineData("#GGGGGG", false)]
    [InlineData("000000", false)]
    [InlineData("#FFF", false)]
    [InlineData("", false)]
    public void IsValidColor_ValidatesHexFormat(string color, bool expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.IsValidColor(color));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0.5, 0.5)]
    [InlineData(2, 1)]
    [InlineData(double.NaN, 0)]
    public void NormalizeProgress_Clamps(double progress, double expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeProgress(progress));
    }

    [Fact]
    public void ProgressFillWidth_ScalesByProgress()
    {
        Assert.Equal(50, CustomSplashStyleValues.ProgressFillWidth(200, 0.25));
        Assert.Equal(0, CustomSplashStyleValues.ProgressFillWidth(200, -1));
        Assert.Equal(200, CustomSplashStyleValues.ProgressFillWidth(200, 3));
    }

    [Fact]
    public void AddRuntimePlaceholders_FillsTimeProgressAndAliases()
    {
        var values = new Dictionary<string, string?>
        {
            ["Version"] = "1.2.3",
            ["Progress"] = "60"
        };

        CustomSplashTextFormatter.AddRuntimePlaceholders(values, new DateTime(2024, 1, 1, 9, 8, 7));

        Assert.Equal("09:08:07", values["Time"]);
        Assert.Equal("09:08", values["TimeShort"]);
        Assert.Equal("2024-01-01", values["Date"]);
        Assert.Equal("2024-01-01 09:08:07", values["DateTime"]);
        Assert.Equal("2024", values["Year"]);
        Assert.Equal("1", values["Month"]);
        Assert.Equal("1", values["Day"]);
        Assert.Equal("9", values["Hour"]);
        Assert.Equal("8", values["Minute"]);
        Assert.Equal("7", values["Second"]);
        Assert.Equal("星期一", values["DayOfWeek"]);
        Assert.Equal("1.2.3", values["AppVersion"]);
        Assert.Equal("60%", values["ProgressPercent"]);
        Assert.False(string.IsNullOrWhiteSpace(values["OS"]));
        Assert.False(string.IsNullOrWhiteSpace(values["PluginVersion"]));
    }

    [Theory]
    [InlineData(0, 8, 0)]
    [InlineData(7, 8, 8)]
    [InlineData(9, 8, 8)]
    [InlineData(15, 8, 16)]
    [InlineData(14, 10, 10)]
    [InlineData(16, 10, 20)]
    [InlineData(3, 0, 3)]
    [InlineData(-3, 0, -3)]
    [InlineData(3, -8, 3)]
    public void SnapToGrid_UsesConfiguredPrecision(double value, double gridSize, double expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.SnapToGrid(value, gridSize));
    }
}
