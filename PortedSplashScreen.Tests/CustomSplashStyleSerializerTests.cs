using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class CustomSplashStyleSerializerTests
{
    private static CustomSplashStyle CreateStyle() => new()
    {
        Id = "sample",
        Name = "示例样式",
        Width = 640,
        Height = 400,
        Images = ["Assets/bg.png"],
        Elements =
        [
            new CustomSplashElement { Kind = CustomSplashElement.KindText, Text = "正在启动", X = 24, Y = 32 },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindImage, ImageKey = "Assets/bg.png",
                Width = 200, Height = 120
            },
            new CustomSplashElement { Kind = CustomSplashElement.KindProgress, Width = 200, Height = 8 },
            new CustomSplashElement { Kind = CustomSplashElement.KindShape, Shape = "Ellipse" }
        ]
    };

    [Fact]
    public void SerializeAndDeserialize_RoundTripsAllFields()
    {
        var original = CreateStyle();

        var json = CustomSplashStyleSerializer.Serialize(original);
        Assert.True(CustomSplashStyleSerializer.TryDeserialize(json, out var parsed, out var error), error);

        Assert.NotNull(parsed);
        Assert.Equal(original.Id, parsed!.Id);
        Assert.Equal(original.Name, parsed.Name);
        Assert.Equal(original.Width, parsed.Width);
        Assert.Equal(original.Images, parsed.Images);
        Assert.Equal(original.Elements.Count, parsed.Elements.Count);
        Assert.Equal(CustomSplashElement.KindProgress, parsed.Elements[2].Kind);
    }

    [Fact]
    public void TryDeserialize_RejectsEmptyContent()
    {
        Assert.False(CustomSplashStyleSerializer.TryDeserialize("", out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void TryDeserialize_RejectsInvalidJson()
    {
        Assert.False(CustomSplashStyleSerializer.TryDeserialize("{ not json", out _, out _));
    }

    [Fact]
    public void TryDeserialize_RejectsOversizedFile()
    {
        var json = new string('a', CustomSplashStyleSerializer.MaxFileBytes + 1);

        Assert.False(CustomSplashStyleSerializer.TryDeserialize(json, out _, out var error));
        Assert.Contains("过大", error);
    }

    [Fact]
    public void TryDeserialize_RejectsUnknownSchemaVersion()
    {
        var json = CustomSplashStyleSerializer.Serialize(new CustomSplashStyle
        {
            Id = "x", Name = "x", SchemaVersion = 99
        });

        Assert.False(CustomSplashStyleSerializer.TryDeserialize(json, out _, out var error));
        Assert.Contains("版本", error);
    }

    [Theory]
    [InlineData("", "名称")]
    [InlineData("id", "")]
    public void Validate_RequiresIdAndName(string id, string name)
    {
        var style = new CustomSplashStyle { Id = id, Name = name };

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Validate_RejectsUnknownElementKind()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement { Kind = "video" });

        Assert.Contains("元素类型", CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Validate_RejectsMissingImageReference()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindImage,
            ImageKey = "Assets/missing.png"
        });

        Assert.Contains("不存在", CustomSplashStyleSerializer.Validate(style));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Validate_RejectsOpacityOutOfRange(double opacity)
    {
        var style = CreateStyle();
        style.Elements[0].Opacity = opacity;

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Validate_RejectsTooManyElements()
    {
        var style = new CustomSplashStyle { Id = "x", Name = "x" };
        for (var i = 0; i <= CustomSplashStyleSerializer.MaxElements; i++)
        {
            style.Elements.Add(new CustomSplashElement());
        }

        Assert.Contains("200", CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Validate_AcceptsDefaultStyle()
    {
        var style = new CustomSplashStyle { Id = "default", Name = "默认" };

        Assert.Null(CustomSplashStyleSerializer.Validate(style));
    }
}
